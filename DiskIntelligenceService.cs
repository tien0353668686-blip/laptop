using System.IO;
using System.Diagnostics;
using Microsoft.VisualBasic.FileIO;

namespace Falco.App.Services;

public sealed class DiskScanItem
{
    public bool Selected { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Path { get; set; } = "";
    public string SizeText { get; set; } = "";
    public long Bytes { get; set; }
    public string Risk { get; set; } = "";
    public string Recommendation { get; set; } = "";
    public bool CanDelete { get; set; }
    public string Kind { get; set; } = "";
}

public sealed class DiskScanReport
{
    public string Drive { get; set; } = "C:\\";
    public long TotalBytes { get; set; }
    public long FreeBytes { get; set; }
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
    public List<DiskScanItem> Items { get; set; } = new();
    public long SafeBytes => Items.Where(x => x.CanDelete && x.Selected).Sum(x => x.Bytes);
}

public static class DiskIntelligenceService
{
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string UserTemp = Path.GetTempPath();

    public static async Task<DiskScanReport> ScanAsync(IProgress<string>? progress = null, CancellationToken token = default)
    {
        return await Task.Run(() => Scan(progress, token), token);
    }

    private static DiskScanReport Scan(IProgress<string>? progress, CancellationToken token)
    {
        var driveRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.System)) ?? "C:\\";
        var drive = new DriveInfo(driveRoot);
        var report = new DiskScanReport { Drive = driveRoot, TotalBytes = drive.TotalSize, FreeBytes = drive.AvailableFreeSpace };
        var rows = new List<DiskScanItem>();

        void Add(string path, string name, string category, string risk, string recommendation, bool canDelete, string kind)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(path)) return;
            long bytes = SafeMeasure(path, token);
            if (bytes <= 0 && !File.Exists(path) && !Directory.Exists(path)) return;
            rows.Add(new DiskScanItem {
                Name=name, Category=category, Path=path, Bytes=bytes,
                SizeText=Format(bytes), Risk=risk, Recommendation=recommendation,
                CanDelete=canDelete, Selected=false, Kind=kind
            });
        }

        progress?.Report("Đang phân tích thư mục chính của ổ C...");
        // Overview of major folders. This is diagnostic only; these rows are never deletable.
        var root = new DirectoryInfo(driveRoot);
        foreach (var dir in SafeDirectories(root))
        {
            token.ThrowIfCancellationRequested();
            var n = dir.Name.TrimEnd('\\');
            var protectedRoot = new[] {"Windows","Program Files","Program Files (x86)","ProgramData","Recovery","System Volume Information","$Recycle.Bin"}.Contains(n, StringComparer.OrdinalIgnoreCase);
            var size = SafeMeasure(dir.FullName, token, 250_000);
            rows.Add(new DiskScanItem {
                Name=n, Category=protectedRoot ? "Hệ thống / ứng dụng" : "Dữ liệu người dùng / khác",
                Path=dir.FullName, Bytes=size, SizeText=Format(size),
                Risk=protectedRoot ? "Cao – được bảo vệ" : "Cần kiểm tra",
                Recommendation=protectedRoot ? "Không xóa cả thư mục. Dùng trình gỡ cài đặt hoặc công cụ Windows." : "Mở vị trí, kiểm tra thư mục con và tệp cá nhân.",
                CanDelete=false, Kind="overview"
            });
        }

        progress?.Report("Đang kiểm tra vùng tạm và bộ nhớ đệm an toàn...");
        Add(UserTemp, "Tệp tạm của tài khoản", "Tệp tạm", "Thấp", "Xóa các mục tạm không bị khóa; ứng dụng có thể tạo lại.", true, "temp");
        Add(Path.Combine(Windows, "Temp"), "Tệp tạm Windows", "Tệp tạm hệ thống", "Trung bình", "Chỉ xóa tệp không bị hệ thống sử dụng; có thể cần quyền quản trị.", true, "temp");
        Add(Path.Combine(Windows, "SoftwareDistribution", "Download"), "Bộ nhớ tải Windows Update", "Bộ nhớ cập nhật", "Windows có thể tải lại bản cập nhật. Không xóa thư mục SoftwareDistribution.", true, "wu");
        Add(Path.Combine(Local, "Microsoft", "Windows", "Explorer"), "Bộ nhớ đệm hình thu nhỏ Explorer", "Bộ nhớ đệm", "Chỉ xóa các tệp thumbcache/iconcache nhận diện được.", true, "thumbs");

        AddBrowserCaches(rows, token);
        AddDeveloperCaches(rows, token);

        progress?.Report("Đang thống kê các tệp lớn trong thư mục cá nhân...");
        AddLargeFiles(rows, token, progress);

        report.Items = rows.OrderByDescending(x => x.Bytes).ToList();
        return report;
    }

    private static void AddBrowserCaches(List<DiskScanItem> rows, CancellationToken token)
    {
        var targets = new[] {
            (Path.Combine(Local,"Google","Chrome","User Data"),"Chrome"),
            (Path.Combine(Local,"Microsoft","Edge","User Data"),"Microsoft Edge"),
            (Path.Combine(Local,"Mozilla","Firefox","Profiles"),"Firefox")
        };
        foreach (var (basePath, browser) in targets)
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(basePath)) continue;
            foreach (var profile in SafeDirectories(new DirectoryInfo(basePath)))
            {
                foreach (var leaf in new[] {"Cache","Code Cache","GPUCache","cache2"})
                {
                    var p = Path.Combine(profile.FullName, leaf);
                    if (!Directory.Exists(p)) continue;
                    var running = Process.GetProcessesByName(browser == "Chrome" ? "chrome" : browser == "Microsoft Edge" ? "msedge" : "firefox").Length > 0;
                    var bytes = SafeMeasure(p, token, 100_000);
                    rows.Add(new DiskScanItem { Name=$"{browser} – {profile.Name} – {leaf}", Category="Bộ nhớ đệm ứng dụng",
                        Path=p, Bytes=bytes, SizeText=Format(bytes), Risk=running ? "Trung bình – trình duyệt đang chạy" : "Thấp",
                        Recommendation=running ? "Đóng trình duyệt rồi quét lại." : "Có thể xóa cache; không xóa Cookies, Login Data hoặc hồ sơ.",
                        CanDelete=!running, Kind="cache" });
                }
            }
        }
    }

    private static void AddDeveloperCaches(List<DiskScanItem> rows, CancellationToken token)
    {
        var targets = new[] {
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".nuget","packages"),"NuGet packages","Có thể cần tải lại gói khi build."),
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".gradle","caches"),"Gradle cache","Có thể cần tải lại dependency Android."),
            (Path.Combine(Local,"pip","Cache"),"Python pip cache","Có thể tải lại gói Python."),
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"AppData","Roaming","npm-cache"),"npm cache","Có thể tạo lại cache npm.")
        };
        foreach (var (p,note,rec) in targets)
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(p)) continue;
            var bytes=SafeMeasure(p,token,150_000);
            rows.Add(new DiskScanItem { Name=note, Category="Cache công cụ phát triển", Path=p, Bytes=bytes,
                SizeText=Format(bytes), Risk="Trung bình", Recommendation=rec+" Chỉ chọn nếu chấp nhận tải lại.", CanDelete=true, Kind="cache" });
        }
    }

    private static void AddLargeFiles(List<DiskScanItem> rows, CancellationToken token, IProgress<string>? progress)
    {
        var roots = new[] {
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
        var found = new List<FileInfo>();
        int seen=0;
        foreach (var r in roots)
        {
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(r));
            while (stack.Count>0 && seen<120_000)
            {
                token.ThrowIfCancellationRequested();
                var d=stack.Pop();
                if (IsSensitiveOrVolatile(d.FullName)) continue;
                try {
                    foreach(var f in d.EnumerateFiles()) { seen++; if(f.Length>=500L*1024*1024) found.Add(f); if(seen>=120_000) break; }
                    foreach(var sub in d.EnumerateDirectories()) if(!IsSensitiveOrVolatile(sub.FullName)) stack.Push(sub);
                } catch { }
            }
        }
        foreach(var f in found.OrderByDescending(x=>x.Length).Take(100))
        {
            rows.Add(new DiskScanItem { Name=f.Name, Category="Tệp cá nhân lớn", Path=f.FullName, Bytes=f.Length,
                SizeText=Format(f.Length), Risk="Cần người dùng xác nhận", Recommendation="Mở vị trí và kiểm tra nội dung. Không tự động xóa tệp cá nhân.",
                CanDelete=false, Kind="largefile" });
        }
    }

    private static bool IsSensitiveOrVolatile(string path)
    {
        var p=path.Replace('/','\\');
        return p.Contains("\\AppData\\",StringComparison.OrdinalIgnoreCase)
            || p.Contains("\\Windows\\",StringComparison.OrdinalIgnoreCase)
            || p.Contains("\\Program Files",StringComparison.OrdinalIgnoreCase)
            || p.Contains("\\ProgramData\\",StringComparison.OrdinalIgnoreCase)
            || p.Contains("\\.git\\",StringComparison.OrdinalIgnoreCase)
            || p.Contains("\\OneDrive\\",StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<DirectoryInfo> SafeDirectories(DirectoryInfo d)
    {
        try { return d.EnumerateDirectories().Where(x => (x.Attributes & FileAttributes.ReparsePoint)==0).ToArray(); }
        catch { return Array.Empty<DirectoryInfo>(); }
    }

    private static long SafeMeasure(string path, CancellationToken token, int maxFiles=300_000)
    {
        if (!Directory.Exists(path)) return 0;
        long total=0; int count=0;
        var stack=new Stack<DirectoryInfo>(); stack.Push(new DirectoryInfo(path));
        while(stack.Count>0 && count<maxFiles)
        {
            token.ThrowIfCancellationRequested();
            var d=stack.Pop();
            try {
                foreach(var f in d.EnumerateFiles()) { count++; try { total=checked(total+f.Length); } catch { } if(count>=maxFiles) break; }
                foreach(var sub in d.EnumerateDirectories()) if((sub.Attributes & FileAttributes.ReparsePoint)==0) stack.Push(sub);
            } catch { }
        }
        return total;
    }

    public static (int deleted, int skipped, long freedEstimate) DeleteSelected(IEnumerable<DiskScanItem> selected)
    {
        int deleted=0, skipped=0; long bytes=0;
        foreach(var item in selected.Where(x=>x.Selected && x.CanDelete))
        {
            try {
                if(!IsApprovedTarget(item.Path,item.Kind)) { skipped++; continue; }
                if(item.Kind=="thumbs")
                {
                    var dir=item.Path;
                    foreach(var f in Directory.EnumerateFiles(dir,"thumbcache_*.db").Concat(Directory.EnumerateFiles(dir,"iconcache_*.db")))
                    {
                        try { FileSystem.DeleteFile(f,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin); deleted++; } catch { skipped++; }
                    }
                }
                else if(Directory.Exists(item.Path))
                {
                    foreach(var f in Directory.EnumerateFiles(item.Path))
                    {
                        try {
                            if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                            FileSystem.DeleteFile(f,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin); deleted++;
                        } catch { skipped++; }
                    }
                    foreach(var d in Directory.EnumerateDirectories(item.Path))
                    {
                        try {
                            if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                            FileSystem.DeleteDirectory(d,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin); deleted++;
                        } catch { skipped++; }
                    }
                }
                else skipped++;
                bytes += item.Bytes;
                AppEnv.Log($"Disk cleanup: {item.Path}");
            } catch(Exception ex) { skipped++; AppEnv.Log($"Disk cleanup failed: {item.Path}: {ex.Message}","WARN"); }
        }
        return (deleted,skipped,bytes);
    }

    private static bool IsApprovedTarget(string path,string kind)
    {
        string p=Path.GetFullPath(path).TrimEnd('\\');
        string[] exact = {
            Path.GetFullPath(UserTemp).TrimEnd('\\'),
            Path.GetFullPath(Path.Combine(Windows,"Temp")).TrimEnd('\\'),
            Path.GetFullPath(Path.Combine(Windows,"SoftwareDistribution","Download")).TrimEnd('\\'),
            Path.GetFullPath(Path.Combine(Local,"Microsoft","Windows","Explorer")).TrimEnd('\\')
        };
        if(kind=="temp" || kind=="wu" || kind=="thumbs") return exact.Contains(p,StringComparer.OrdinalIgnoreCase);
        if(kind=="cache")
        {
            return p.Contains("\\Google\\Chrome\\User Data\\",StringComparison.OrdinalIgnoreCase)
                || p.Contains("\\Microsoft\\Edge\\User Data\\",StringComparison.OrdinalIgnoreCase)
                || p.Contains("\\Mozilla\\Firefox\\Profiles\\",StringComparison.OrdinalIgnoreCase)
                || p.EndsWith("\\.nuget\\packages",StringComparison.OrdinalIgnoreCase)
                || p.EndsWith("\\.gradle\\caches",StringComparison.OrdinalIgnoreCase)
                || p.EndsWith("\\pip\\Cache",StringComparison.OrdinalIgnoreCase)
                || p.EndsWith("\\npm-cache",StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    public static string Format(long bytes)
    {
        string[] units={"B","KB","MB","GB","TB"}; double v=bytes; int i=0;
        while(v>=1024 && i<units.Length-1){v/=1024;i++;}
        return $"{v:0.##} {units[i]}";
    }
}
