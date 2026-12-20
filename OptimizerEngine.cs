using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HPPCMaster;

/// <summary>Read-only health assessment plus narrowly-scoped cleanup of recreatable temp files.</summary>
internal sealed class OptimizerEngine
{
    internal sealed record Assessment(double CpuPercent, double RamUsedGb, double RamTotalGb,
        double RamPercent, double DiskFreeGb, double DiskTotalGb, double DiskFreePercent,
        long UserTempBytes, long WindowsTempBytes, int TempFiles, int LockedOrSkipped,
        IReadOnlyList<string> Recommendations);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile;
        public ulong TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    internal Assessment Analyze(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        double cpu = ReadCpu(token);
        var memory = ReadMemory();
        var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
        double free = drive.AvailableFreeSpace / 1073741824d;
        double total = drive.TotalSize / 1073741824d;
        string userTemp = Path.GetTempPath();
        string windowsTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");
        var user = MeasureTemp(userTemp, token);
        var win = MeasureTemp(windowsTemp, token);
        var recommendations = new List<string>();
        if (memory.Percent >= 92) recommendations.Add("RAM đang ở mức rất cao. Kiểm tra ứng dụng chiếm bộ nhớ; không dùng RAM cleaner cưỡng ép.");
        else if (memory.Percent >= 80) recommendations.Add("RAM đang tải cao. Đóng ứng dụng hoặc tab trình duyệt không sử dụng.");
        if (cpu >= 85) recommendations.Add("CPU đang tải cao tại thời điểm đo. Kiểm tra tiến trình trong Task Manager.");
        if (total > 0 && free / total * 100 < 15) recommendations.Add("Ổ hệ thống còn dưới 15%. Mở Phân tích dung lượng để tìm nguyên nhân trước khi xóa.");
        if (user.Bytes + win.Bytes > 256L * 1024 * 1024) recommendations.Add("Có dữ liệu tạm có thể xem xét dọn. File đang sử dụng sẽ được bỏ qua.");
        if (recommendations.Count == 0) recommendations.Add("Chưa phát hiện chỉ số vượt ngưỡng cảnh báo cơ bản.");
        return new Assessment(cpu, memory.UsedGb, memory.TotalGb, memory.Percent, free, total,
            total > 0 ? free / total * 100 : 0, user.Bytes, win.Bytes, user.Files + win.Files,
            user.Skipped + win.Skipped, recommendations);
    }

    internal (int Deleted, int Skipped, long BytesFreed) CleanTemporaryFiles(CancellationToken token)
    {
        int deleted = 0, skipped = 0; long bytes = 0;
        var roots = new[] { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") }
            .Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (string root in roots)
        {
            token.ThrowIfCancellationRequested();
            // Do not traverse reparse points; delete files only, then empty directories bottom-up.
            var dirs = new Stack<string>(); dirs.Push(root);
            var visited = new List<string>();
            while (dirs.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                string dir = dirs.Pop(); visited.Add(dir);
                try
                {
                    foreach (string file in Directory.EnumerateFiles(dir))
                    {
                        try
                        {
                            var info = new FileInfo(file);
                            if ((info.Attributes & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                            long length = info.Length;
                            File.SetAttributes(file, FileAttributes.Normal);
                            File.Delete(file); deleted++; bytes += length;
                        }
                        catch { skipped++; }
                    }
                    foreach (string sub in Directory.EnumerateDirectories(dir))
                    {
                        try
                        {
                            if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                            dirs.Push(sub);
                        }
                        catch { skipped++; }
                    }
                }
                catch { skipped++; }
            }
            foreach (string dir in visited.OrderByDescending(x => x.Length))
            {
                if (string.Equals(dir, root, StringComparison.OrdinalIgnoreCase)) continue;
                try { Directory.Delete(dir, false); } catch { /* non-empty/in-use directories remain */ }
            }
        }
        return (deleted, skipped, bytes);
    }

    private static (double UsedGb, double TotalGb, double Percent) ReadMemory()
    {
        var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref m) || m.TotalPhys == 0) return (0, 0, 0);
        double total = m.TotalPhys / 1073741824d, available = m.AvailPhys / 1073741824d;
        return (total - available, total, m.MemoryLoad);
    }

    private static double ReadCpu(CancellationToken token)
    {
        try
        {
            using var counter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
            _ = counter.NextValue();
            if (token.WaitHandle.WaitOne(400)) token.ThrowIfCancellationRequested();
            return Math.Clamp(counter.NextValue(), 0, 100);
        }
        catch { return -1; }
    }

    private static (long Bytes, int Files, int Skipped) MeasureTemp(string root, CancellationToken token)
    {
        long bytes = 0; int files = 0, skipped = 0;
        if (!Directory.Exists(root)) return (0, 0, 0);
        var dirs = new Stack<string>(); dirs.Push(root);
        while (dirs.Count > 0)
        {
            token.ThrowIfCancellationRequested(); string dir = dirs.Pop();
            try
            {
                foreach (string file in Directory.EnumerateFiles(dir))
                    try { var fi = new FileInfo(file); if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) { skipped++; continue; } bytes += fi.Length; files++; }
                    catch { skipped++; }
                foreach (string sub in Directory.EnumerateDirectories(dir))
                    try { if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) == 0) dirs.Push(sub); else skipped++; }
                    catch { skipped++; }
            }
            catch { skipped++; }
        }
        return (bytes, files, skipped);
    }
}
