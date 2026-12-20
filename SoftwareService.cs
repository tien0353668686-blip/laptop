using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Falco.App.Services;

public class AppRow
{
    public string Name, Version, SizeText, UninstallString, KeyPath;
    public string Kind = "Win32", PackageFullName = "", Publisher = "";
    public bool IsProtected;
    public double SizeMB;
}
public class StartupRow { public string Name, Command, Location, Kind, RunKey; public bool Enabled = true; }
public class ResidueRow { public string Path, Note; public bool Checked; }
public class TaskRow { public string Name, Path, Action, State; }

/// <summary>软件页：启动项（含启停/删除）/ 已安装应用 / 卸载残留（C# 移植）。</summary>
public static class SoftwareService
{
    // StartupApproved 值格式：12 字节，首字节 2=启用、3=禁用（后 8 字节为 FILETIME）
    private static byte[] ApprovedPayload(bool enabled)
        => enabled ? new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 } : new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

    private static bool IsDisabled(RegistryKey ak, string name)
    {
        if (ak == null) return false;
        var v = ak.GetValue(name) as byte[];
        return v != null && v.Length > 0 && v[0] == 3;
    }

    public static List<StartupRow> GetStartups()
    {
        var rows = new List<StartupRow>();
        var keys = new[]
        {
            (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKCU Run", "hkcu",
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"),
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKLM Run", "hklm",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "HKLM Run (32)", "hklm32",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32"),
        };
        foreach (var (hive, sub, loc, kind, approved) in keys)
        {
            using var k = hive.OpenSubKey(sub);
            if (k == null) continue;
            using var ak = hive.OpenSubKey(approved);
            foreach (var name in k.GetValueNames())
                rows.Add(new StartupRow
                {
                    Name = name,
                    Command = $"{k.GetValue(name)}",
                    Location = loc,
                    Kind = kind,
                    RunKey = sub,
                    Enabled = !IsDisabled(ak, name)
                });
        }
        // 启动文件夹（shell:startup）
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        if (Directory.Exists(folder))
        {
            using var ak = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder");
            foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*.lnk"))
                rows.Add(new StartupRow
                {
                    Name = Path.GetFileNameWithoutExtension(f.Name),
                    Command = ResolveShortcut(f.FullName) ?? f.FullName,
                    Location = Lang.T("soft.startup.folder"),
                    Kind = "folder",
                    RunKey = f.FullName,
                    Enabled = !IsDisabled(ak, f.Name)
                });
        }
        return rows;
    }

    /// <summary>启用/禁用启动项：写 Explorer\StartupApproved 二进制值（Windows 任务管理器同机制）。HKLM 需管理员。</summary>
    public static void SetStartupEnabled(StartupRow s, bool enabled)
    {
        BackupStartup(s);
        var approved = s.Kind switch
        {
            "hkcu" => @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
            "hklm" => @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
            "hklm32" => @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32",
            _ => @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder",
        };
        var hive = s.Kind == "hkcu" || s.Kind == "folder" ? Registry.CurrentUser : Registry.LocalMachine;
        using var k = hive.CreateSubKey(approved);
        k.SetValue(s.Name, ApprovedPayload(enabled), RegistryValueKind.Binary);
        AppEnv.Log($"启动项{(enabled ? "已启用" : "已禁用")}：{s.Name}");
    }

    /// <summary>删除启动项：注册表值移除（含 StartupApproved 清理）/ 快捷方式进回收站。先备份。</summary>
    public static void DeleteStartup(StartupRow s)
    {
        BackupStartup(s);
        if (s.Kind == "folder")
        {
            if (File.Exists(s.RunKey))
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(s.RunKey,
                    Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            AppEnv.Log($"启动项已删除（回收站）：{s.Name}");
            return;
        }
        var (hive, sub, approved) = s.Kind switch
        {
            "hkcu" => (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run",
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"),
            "hklm" => (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"),
            _ => (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32"),
        };
        using (var k = hive.CreateSubKey(sub))
            k.DeleteValue(s.Name, false);
        using (var ak = hive.CreateSubKey(approved))
            ak.DeleteValue(s.Name, false);
        AppEnv.Log($"启动项已删除（已备份）：{s.Name}");
    }

    private static void BackupStartup(StartupRow s)
    {
        try
        {
            var safe = new string(s.Name.Where(char.IsLetterOrDigit).ToArray());
            if (safe.Length == 0) safe = "item";
            File.WriteAllText(Path.Combine(AppEnv.BackupDir, $"startup-{safe}.json"),
                JsonSerializer.Serialize(new { s.Name, s.Command, s.Location, s.Kind, s.RunKey, s.Enabled },
                    new JsonSerializerOptions { WriteIndented = true }));
            AppEnv.Log($"启动项已备份：{s.Name}");
        }
        catch (Exception ex) { AppEnv.Log($"启动项备份失败：{s.Name}：{ex.Message}", "WARN"); }
    }

    // ---------- 计划任务（COM Schedule.Service，免依赖；TriggerType：8=开机 9=登录） ----------

    /// <summary>计划任务：登录/启动触发的第三方任务（Microsoft 系统任务过滤，误禁风险高）。</summary>
    public static List<TaskRow> GetLogonTasks()
    {
        var rows = new List<TaskRow>();
        try
        {
            dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            svc.Connect();
            dynamic folder = svc.GetFolder("\\");
            dynamic tasks = folder.GetTasks(1);   // 1 = 递归子文件夹
            foreach (var t in tasks)
            {
                try
                {
                    string path = t.Path;
                    if (path.StartsWith("\\Microsoft", StringComparison.OrdinalIgnoreCase)) continue;
                    int state = (int)t.State;
                    bool hasLogon = false;
                    string actionText = "";
                    foreach (var trig in t.Definition.Triggers)
                    {
                        if ((int)trig.TriggerType is 8 or 9) { hasLogon = true; break; }   // BOOT / LOGON
                    }
                    if (!hasLogon) continue;
                    foreach (var a in t.Definition.Actions)
                    {
                        try { actionText = $"{a.Path} {a.Arguments}".Trim(); } catch { }
                        if (actionText.Length > 0) break;
                    }
                    rows.Add(new TaskRow
                    {
                        Name = t.Name,
                        Path = path,
                        Action = actionText,
                        State = state switch { 1 => "Disabled", 3 => "Ready", 4 => "Running", _ => state.ToString() }
                    });
                }
                catch { /* 单个任务读取失败跳过 */ }
            }
        }
        catch (Exception ex) { AppEnv.Log($"计划任务枚举失败：{ex.Message}", "WARN"); }
        return rows.OrderBy(r => r.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>禁用计划任务（不提供删除——第三方计划任务误删风险高，可回任务计划程序手工管理）。</summary>
    public static void DisableTask(string path)
    {
        dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        svc.Connect();
        var idx = path.LastIndexOf('\\');
        var folderPath = idx <= 0 ? "\\" : path[..idx];
        var taskName = path[(idx + 1)..];
        dynamic folder = svc.GetFolder(folderPath);
        dynamic task = folder.GetTask(taskName);
        task.Enabled = false;
        AppEnv.Log($"计划任务已禁用：{path}");
    }

    public static List<AppRow> GetInstalledApps()
    {
        var rows = new List<AppRow>();
        var paths = new[]
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        };
        foreach (var (hive, sub) in new[] { (Registry.LocalMachine, paths[0]), (Registry.LocalMachine, paths[1]), (Registry.CurrentUser, paths[2]) })
        {
            using var baseKey = hive.OpenSubKey(sub);
            if (baseKey == null) continue;
            foreach (var subName in baseKey.GetSubKeyNames())
            {
                using var k = baseKey.OpenSubKey(subName);
                var name = k?.GetValue("DisplayName") as string;
                if (string.IsNullOrEmpty(name)) continue;
                if ((int?)k.GetValue("SystemComponent") == 1 && !name.Contains("Microsoft Edge", StringComparison.OrdinalIgnoreCase)) continue;
                var est = k.GetValue("EstimatedSize") as int?;
                rows.Add(new AppRow
                {
                    Name = name,
                    Version = k.GetValue("DisplayVersion") as string ?? "",
                    SizeMB = est.HasValue ? est.Value / 1024.0 : 0,
                    SizeText = est.HasValue ? $"{est.Value / 1024.0:0.#} MB" : "—",
                    UninstallString = k.GetValue("UninstallString") as string ?? k.GetValue("QuietUninstallString") as string ?? "",
                    KeyPath = $"{hive.Name}\\{sub}\\{subName}"
                });
            }
        }
        // Store/UWP packages for the signed-in user. Never enumerate/remove framework packages as normal apps.
        try
        {
            var ps = "Get-AppxPackage | Select-Object Name,PackageFullName,Publisher,IsFramework | ConvertTo-Csv -NoTypeInformation";
            var output = RunPowerShell(ps, 20000);
            var lines = output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).Skip(1);
            foreach (var line in lines)
            {
                var cols = ParseCsvLine(line);
                if (cols.Count < 4 || string.IsNullOrWhiteSpace(cols[0]) || string.IsNullOrWhiteSpace(cols[1])) continue;
                var name = cols[0];
                var framework = string.Equals(cols[3], "True", StringComparison.OrdinalIgnoreCase);
                if (framework) continue;
                bool protectedApp = IsProtectedPackage(name);
                rows.Add(new AppRow
                {
                    Name = name,
                    Version = "Microsoft Store / UWP",
                    SizeText = "—",
                    Kind = "Appx",
                    PackageFullName = cols[1],
                    Publisher = cols[2],
                    KeyPath = "Appx:" + cols[1],
                    IsProtected = protectedApp
                });
            }
        }
        catch (Exception ex) { AppEnv.Log($"Store 应用枚举失败：{ex.Message}", "WARN"); }

        return rows.GroupBy(r => r.KeyPath, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                   .OrderBy(r => r.IsProtected).ThenByDescending(r => r.SizeMB).ThenBy(r => r.Name).ToList();
    }

    private static bool IsProtectedPackage(string name)
    {
        string[] protectedNames = { "Microsoft.WindowsStore", "Microsoft.StorePurchaseApp", "Microsoft.Windows.SecHealthUI",
            "Microsoft.Windows.StartMenuExperienceHost", "Microsoft.Windows.ShellExperienceHost", "Microsoft.Windows.CloudExperienceHost",
            "Microsoft.AAD.BrokerPlugin", "Microsoft.AccountsControl", "Microsoft.LockApp", "Microsoft.Win32WebViewHost",
            "Microsoft.VCLibs", "Microsoft.NET.Native", "Microsoft.UI.Xaml", "Microsoft.WindowsAppRuntime",
            "Microsoft.DesktopAppInstaller", "MicrosoftWindows.Client.WebExperience" };
        return protectedNames.Any(x => name.StartsWith(x, StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>(); var value = new System.Text.StringBuilder(); bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"' && quoted && i + 1 < line.Length && line[i + 1] == '"') { value.Append('"'); i++; }
            else if (c == '"') quoted = !quoted;
            else if (c == ',' && !quoted) { result.Add(value.ToString()); value.Clear(); }
            else value.Append(c);
        }
        result.Add(value.ToString()); return result;
    }

    private static string RunPowerShell(string command, int timeoutMs)
    {
        using var p = new Process();
        p.StartInfo = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + command.Replace("\"", "`\"") + "\"")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        p.Start(); var output = p.StandardOutput.ReadToEnd();
        if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } throw new TimeoutException("PowerShell 超时"); }
        if (p.ExitCode != 0) throw new InvalidOperationException(p.StandardError.ReadToEnd());
        return output;
    }

    public static void Uninstall(AppRow app)
    {
        if (app == null) throw new ArgumentNullException(nameof(app));
        if (app.IsProtected) throw new InvalidOperationException("这是 Windows 关键组件，HP PC MASTER 已阻止卸载，避免系统、开始菜单或安全中心异常。");
        AppEnv.Log($"调用卸载：{app.Name}（{app.Kind}）");
        if (string.Equals(app.Kind, "Appx", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(app.PackageFullName) || !app.PackageFullName.StartsWith(app.Name + "_", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Thông tin gói không hợp lệ; đã hủy để bảo vệ hệ thống.");
            var safe = app.PackageFullName.Replace("'", "''");
            RunPowerShell("$p = Get-AppxPackage -PackageTypeFilter Main,Bundle | Where-Object { $_.PackageFullName -eq '" + safe + "' }; if ($null -eq $p) { throw 'Không tìm thấy gói'; }; Remove-AppxPackage -Package $p -ErrorAction Stop", 120000);
            return;
        }
        if (string.IsNullOrWhiteSpace(app.UninstallString)) throw new InvalidOperationException("Ứng dụng không cung cấp lệnh gỡ cài đặt. Hãy gỡ trong Cài đặt Windows.");
        // Launch the vendor's own uninstaller; do not delete program folders or registry keys manually.
        var uninstall = app.UninstallString.Trim();
        if (uninstall.StartsWith("MsiExec", StringComparison.OrdinalIgnoreCase))
            uninstall = System.Text.RegularExpressions.Regex.Replace(uninstall, @"(?i)(\s)/I(?=\s*\{)", "$1/X");
        Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" " + uninstall) { UseShellExecute = false, CreateNoWindow = true });
    }

    // ---------- 一键清预装（OEM bloatware；静默开关表参考 Bulk-Crap-Uninstaller，Apache-2.0，与本 GPL-3.0 项目兼容） ----------

    // 渲染验证：--dev-bloat 注入演示行（含一条"需交互"行），卸载走 cmd /c exit 0 安全可跑通全流程
    internal static readonly bool DevBloat =
        Environment.GetCommandLineArgs().Any(a => a == "--dev-bloat");

    public class BloatRow
    {
        public string Name, Publisher, Reason, Command, KeyPath;
        public bool Silent;    // false = 无静默开关，需交互确认，不参与一键卸载
        public bool Checked;
    }

    // 识别规则：(匹配串, 类别资源键, 高置信=默认勾选)。对"名称 + 发布者"做不区分大小写包含匹配；
    // 匹配串允许中文（如厂商预装管家），仅用于匹配、不用于显示。宁缺勿滥：误杀已付费软件比漏杀更糟。
    private static readonly (string match, string reasonKey, bool high)[] BloatRules =
    {
        ("mcafee",                "bloat.trialav",   true),
        ("norton",                "bloat.trialav",   true),
        ("wildtangent",           "bloat.trialgame", true),
        ("bing bar",              "bloat.toolbar",   true),
        ("ask toolbar",           "bloat.toolbar",   true),
        ("yahoo toolbar",         "bloat.toolbar",   true),
        ("google toolbar",        "bloat.toolbar",   true),
        ("hao123",                "bloat.toolbar",   true),
        ("supportassist",         "bloat.vendor",    false),
        ("hp support assistant",  "bloat.vendor",    false),
        ("lenovo vantage",        "bloat.vendor",    false),
        ("联想软件管家",           "bloat.vendor",    false),
        ("myasus",                "bloat.vendor",    false),
        ("armoury crate",         "bloat.vendor",    false),
        ("acer care",             "bloat.vendor",    false),
        ("msi center",            "bloat.vendor",    false),
        ("dell digital delivery", "bloat.vendor",    false),
    };

    /// <summary>扫描预装/推广软件：注册表卸载项（SystemComponent 项排除）匹配识别名单；
    /// 能构造静默命令的标记 Silent（默认按置信度勾选），其余保留展示但不参与一键卸载。</summary>
    public static List<BloatRow> ScanBloat()
    {
        if (DevBloat)
            return new List<BloatRow>
            {
                new() { Name = "WildTangent Games", Publisher = "WildTangent, Inc.", Reason = Lang.T("bloat.trialgame"),
                        Command = "cmd.exe /c exit 0", KeyPath = "demo", Silent = true, Checked = true },
                new() { Name = "Example Vendor Helper", Publisher = "ExampleOEM", Reason = Lang.T("bloat.vendor"),
                        KeyPath = "demo2", Silent = false, Checked = false },
            };

        var rows = new List<BloatRow>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bases = new[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        };
        foreach (var (hive, sub) in bases)
        {
            using var baseKey = hive.OpenSubKey(sub);
            if (baseKey == null) continue;
            foreach (var subName in baseKey.GetSubKeyNames())
            {
                using var k = baseKey.OpenSubKey(subName);
                var name = k?.GetValue("DisplayName") as string;
                if (string.IsNullOrEmpty(name)) continue;
                if ((int?)k.GetValue("SystemComponent") == 1 && !name.Contains("Microsoft Edge", StringComparison.OrdinalIgnoreCase)) continue;
                var publisher = k.GetValue("Publisher") as string ?? "";
                var hay = $"{name} {publisher}".ToLowerInvariant();
                var rule = BloatRules.FirstOrDefault(r => hay.Contains(r.match));
                if (rule.match == null) continue;
                if (!seen.Add(subName)) continue;
                var (cmd, silent) = BuildSilentCommand(
                    k.GetValue("QuietUninstallString") as string ?? "",
                    k.GetValue("UninstallString") as string ?? "", subName, k);
                rows.Add(new BloatRow
                {
                    Name = name, Publisher = publisher, Reason = Lang.T(rule.reasonKey),
                    Command = cmd, KeyPath = $"{hive.Name}\\{sub}\\{subName}",
                    Silent = silent, Checked = silent && rule.high
                });
            }
        }
        return rows.OrderByDescending(r => r.Checked).ThenBy(r => r.Silent ? 0 : 1).ToList();
    }

    /// <summary>构造静默卸载命令：QuietUninstallString 原样 &gt; MSI /qn /X{产品码} &gt; Inno /VERYSILENT &gt; NSIS /S &gt; 不可静默。
    /// Inno（uninsNNN.exe）/NSIS（un*.exe）按卸载器 exe 名判定，开关为各自官方文档标准值。</summary>
    private static (string cmd, bool silent) BuildSilentCommand(string quiet, string unst, string keyName, RegistryKey k)
    {
        if (!string.IsNullOrWhiteSpace(quiet)) return (quiet.Trim(), true);
        if (string.IsNullOrWhiteSpace(unst)) return (null, false);

        if (!Guid.TryParse(keyName, out var guid))
        {
            var bpk = k.GetValue("BundleProviderKey") as string;
            if (bpk != null) Guid.TryParse(bpk.Trim('{', '}'), out guid);
        }
        if (guid != Guid.Empty)
            return ($"MsiExec.exe /qn /X{guid:B} REBOOT=ReallySuppress /norestart", true);

        var (exe, _) = SplitCommand(unst);
        var exeName = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
        if (exeName.StartsWith("unins"))   // Inno Setup：unins000/001...
            return (unst.TrimEnd() + " /VERYSILENT /SUPPRESSMSGBOXES /NORESTART", true);
        if (exeName.StartsWith("un") && exeName.Length <= 10)   // NSIS：uninst/un_a 等
            return (unst.TrimEnd() + " /S", true);
        return (null, false);
    }

    /// <summary>逐个静默卸载（串行，单应用上限 10 分钟）。返回 (成功数, 失败明细)。
    /// 退出码 3010 = 成功但需重启；DryRun（--dev-dryuninstall）只记日志不执行。</summary>
    public static (int ok, List<(string name, string why)> failed) UninstallBulk(
        IReadOnlyList<BloatRow> apps, Action<string> progress)
    {
        int ok = 0;
        var failed = new List<(string, string)>();
        for (int i = 0; i < apps.Count; i++)
        {
            var app = apps[i];
            progress?.Invoke(Lang.F("bloat.progress", i + 1, apps.Count, app.Name));
            try
            {
                if (DryRun) { AppEnv.Log($"[dry] 静默卸载 {app.Name}：{app.Command}"); Thread.Sleep(800); ok++; continue; }
                var (exe, args) = SplitCommand(app.Command);
                using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true });
                if (!p.WaitForExit(600000)) { try { p.Kill(); } catch { } failed.Add((app.Name, "timeout")); continue; }
                if (p.ExitCode is 0 or 3010) { ok++; AppEnv.Log($"预装已卸载：{app.Name}（退出码 {p.ExitCode}）"); }
                else failed.Add((app.Name, $"exit {p.ExitCode}"));
            }
            catch (Exception ex) { failed.Add((app.Name, ex.Message)); }
        }
        return (ok, failed);
    }

    // 渲染/测试开关：只记日志不真正执行卸载
    internal static readonly bool DryRun =
        Environment.GetCommandLineArgs().Any(a => a == "--dev-dryuninstall");

    /// <summary>引号感知地拆分命令行首 token（exe 路径）与剩余参数。</summary>
    private static (string exe, string args) SplitCommand(string cmd)
    {
        cmd = cmd.Trim();
        if (cmd.StartsWith("\""))
        {
            var end = cmd.IndexOf('"', 1);
            if (end > 0) return (cmd[1..end], cmd[(end + 1)..].TrimStart());
        }
        var sp = cmd.IndexOf(' ');
        return sp < 0 ? (cmd, "") : (cmd[..sp], cmd[(sp + 1)..].TrimStart());
    }

    /// <summary>卸载残留：数据目录 / 失效卸载键 / 死快捷方式（保守策略：疑似共享默认不勾选）。</summary>
    public static List<ResidueRow> ScanResidue()
    {
        var rows = new List<ResidueRow>();
        var installedApps = GetInstalledApps().Select(a => a.Name.ToLowerInvariant()).ToList();
        var installed = string.Join("|", installedApps);
        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)),
        };
        foreach (var root in roots)
        {
            DirectoryInfo dir;
            try { dir = new DirectoryInfo(root); } catch { continue; }
            foreach (var sub in dir.EnumerateDirectories())
            {
                if (IsSystemFolder(sub.Name)) continue;
                var size = CleanService.MeasureMB(sub.FullName);
                if (size < 1) continue;
                var nameLower = sub.Name.ToLowerInvariant();
                // 词边界匹配（避免 "code" 误保护 "vscode"）或全名相等（CJK 名无 \b 边界，保底直接相等）
                var possiblyShared = installedApps.Contains(nameLower)
                                     || Regex.IsMatch(installed, @"\b" + Regex.Escape(nameLower) + @"\b");
                rows.Add(new ResidueRow
                {
                    Path = sub.FullName,
                    Note = possiblyShared ? Lang.F("soft.residue.shared", size.ToString("0.#")) : $"{size:0.#} MB",
                    Checked = !possiblyShared
                });
            }
        }

        // 失效快捷方式
        foreach (var lnk in EnumerateShortcuts())
        {
            try
            {
                var target = ResolveShortcut(lnk);
                if (target != null && !File.Exists(target) && !Directory.Exists(target))
                    rows.Add(new ResidueRow { Path = lnk, Note = Lang.T("soft.residue.dead"), Checked = true });
            }
            catch { }
        }
        return rows.OrderByDescending(r => r.Checked).ToList();
    }

    private static bool IsSystemFolder(string name)
        => name[0] == '.' || name is "Microsoft" or "Programs" or "Temp" or "Packages" or "Google" or "Mozilla" or "Adobe"
           or "win32" or "CMake" or "Python" or "pip" or "npm" or "pnpm" or "NuGet" or "Docker" or "GitHub" or "Claude";

    private static IEnumerable<string> EnumerateShortcuts()
    {
        var dirs = new[] {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
        };
        foreach (var d in dirs.Where(Directory.Exists))
            foreach (var f in new DirectoryInfo(d).EnumerateFiles("*.lnk", SearchOption.AllDirectories))
                yield return f.FullName;
    }

    private static string ResolveShortcut(string lnk)
    {
        try
        {
            var ws = Type.GetTypeFromProgID("WScript.Shell");
            var shell = Activator.CreateInstance(ws);
            var s = ws.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
            return ws.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, s, null) as string;
        }
        catch { return null; }
    }
}

/// <summary>分析页：关键服务 / 大文件 / 目录占用（C# 移植）。</summary>
public static class AnalyzeService
{
    public static List<(string name, string state, string startType)> GetKeyServices()
    {
        var list = new List<(string, string, string)>();
        foreach (var n in new[] { "SysMain", "WSearch", "DoSvc", "wuauserv", "WinDefend", "BITS", "Themes", "AudioSrv" })
        {
            var st = ScService.State(n) ?? Lang.T("ana.svc.missing");
            var sst = ScService.StartType(n) ?? "—";
            list.Add((n, st, sst));
        }
        return list;
    }

    public record BigFile(string Path, double SizeMB, string Modified);

    public static List<BigFile> ScanBigFiles(string root, int minMB, int top = 100)
    {
        var min = minMB * 1024L * 1024;
        return new DirectoryInfo(root)
            .EnumerateFiles("*", SearchOption.AllDirectories)
            .Where(f => f.Length >= min)
            .OrderByDescending(f => f.Length)
            .Take(top)
            .Select(f => new BigFile(f.FullName, f.Length / 1024.0 / 1024, f.LastWriteTime.ToString("yyyy-MM-dd")))
            .ToList();
    }

    public record DirRow(string Name, string SizeText, int Files, string FullPath, double SizeMB);

    public static List<DirRow> ScanFolders(string root)
    {
        var rows = new List<DirRow>();
        foreach (var d in new DirectoryInfo(root).EnumerateDirectories())
        {
            double mb = 0; int files = 0;
            try
            {
                foreach (var f in d.EnumerateFiles("*", SearchOption.AllDirectories))
                { mb += f.Length; files++; }
            }
            catch { }
            rows.Add(new DirRow(d.Name, Models.Format.Bytes(mb), files, d.FullName, mb / 1024 / 1024));
        }
        return rows.OrderByDescending(r => r.SizeMB).ToList();
    }
}
