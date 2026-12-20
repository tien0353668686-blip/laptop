using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Falco.App.Services;

/// <summary>RAM guardian: only terminates processes explicitly allowed by the user.</summary>
public sealed class RamGuardianService : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private class MEMORYSTATUSEX { public uint dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>(); public uint dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX s);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    { "system", "registry", "smss", "csrss", "wininit", "services", "lsass", "winlogon", "svchost", "fontdrvhost", "dwm", "explorer", "sihost", "ctfmon", "spoolsv", "audiodg", "securityhealthservice", "msmpeng", "nissrv", "searchindexer", "runtimebroker", "startmenuexperiencehost", "shellexperiencehost", "applicationframehost", "taskhostw", "conhost", "dllhost", "wudfhost", "hp_pc_master", "msedge", "chrome", "firefox", "brave", "opera", "zalo", "teams", "outlook", "winword", "excel", "powerpnt", "code", "devenv", "idea64", "java", "adb" };
    private readonly Timer _timer;
    private readonly HashSet<string> _approved = new(StringComparer.OrdinalIgnoreCase);
    private int _busy;
    public event Action<string> StatusChanged;
    public bool IsRunning { get; private set; }
    public int RamThresholdPercent { get; set; } = 90;
    public long MinWorkingSetBytes { get; set; } = 600L * 1024 * 1024;

    public RamGuardianService() { _timer = new Timer(_ => Tick(), null, Timeout.Infinite, Timeout.Infinite); }
    public static IReadOnlyList<(string Name, string Display, long Ram)> GetCandidates()
    {
        var rows = new Dictionary<string, (string, long)>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses()) try
        {
            var n = p.ProcessName;
            if (Protected.Contains(n) || p.Id == Environment.ProcessId || string.IsNullOrWhiteSpace(n)) continue;
            long ws = p.WorkingSet64;
            if (ws < 150L * 1024 * 1024) continue;
            if (!rows.TryGetValue(n, out var old) || ws > old.Item2) rows[n] = (n, ws);
        } catch { } finally { p.Dispose(); }
        return rows.Select(x => (x.Key, x.Value.Item1, x.Value.Item2)).OrderByDescending(x => x.Item3).Take(40).ToList();
    }
    public void SetApproved(IEnumerable<string> names) { _approved.Clear(); foreach (var n in names) if (!Protected.Contains(n)) _approved.Add(n); }
    public void Start() { IsRunning = true; _timer.Change(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)); StatusChanged?.Invoke("Đã bật giám sát RAM. Chỉ ứng dụng bạn chọn mới được xem xét đóng."); }
    public void Stop() { IsRunning = false; _timer.Change(Timeout.Infinite, Timeout.Infinite); StatusChanged?.Invoke("Đã tắt giám sát RAM tự động."); }
    private void Tick()
    {
        if (!IsRunning || _approved.Count == 0 || Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var mem = new MEMORYSTATUSEX(); if (!GlobalMemoryStatusEx(mem) || mem.dwMemoryLoad < RamThresholdPercent) return;
            GetWindowThreadProcessId(GetForegroundWindow(), out uint foregroundPid);
            int closed = 0;
            foreach (var name in _approved.ToArray())
            foreach (var p in Process.GetProcessesByName(name)) try
            {
                if (p.Id == foregroundPid || p.Id == Environment.ProcessId || Protected.Contains(p.ProcessName)) continue;
                if (p.MainWindowHandle != IntPtr.Zero && p.Id == foregroundPid) continue;
                if (p.WorkingSet64 < MinWorkingSetBytes) continue;
                // Never force-close an app that owns a visible window; it may contain unsaved work.
                if (p.MainWindowHandle != IntPtr.Zero) continue;
                p.Kill(false); closed++;
            } catch { } finally { p.Dispose(); }
            if (closed > 0) StatusChanged?.Invoke($"RAM đang ở mức {mem.dwMemoryLoad}%. Đã đóng {closed} tiến trình nền thuộc danh sách bạn cho phép.");
            else StatusChanged?.Invoke($"RAM {mem.dwMemoryLoad}%. Không tìm thấy ứng dụng nền đủ điều kiện để đóng.");
        }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }
    public void Dispose() { Stop(); _timer.Dispose(); }
}
