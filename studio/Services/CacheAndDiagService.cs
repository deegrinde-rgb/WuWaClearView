using System.IO;
using System.Text;

namespace WuWaClearViewStudio.Services;

public sealed class DiskCacheSummary
{
    public string CacheDir { get; set; } = "";
    public int TotalFiles { get; set; }
    public int PatchedFiles { get; set; }
    public int NoMatchFiles { get; set; }
    public double TotalSizeMb { get; set; }
}

public sealed class HealthDiagSummary
{
    public bool ReShadeLoadedOk { get; set; }
    public bool AddonLoadedOk { get; set; }
    public string LoadedAddonVersionLine { get; set; } = "尚未检测到加载记录";
    public string GpuInfoLine { get; set; } = "未读取到显卡信息";
    public string LastLogTime { get; set; } = "";
    public string RawDiagnosticReport { get; set; } = "";
    public string ReShadeLogTail { get; set; } = "";
}

public static class CacheAndDiagService
{
    public static string ResolveCacheDirectory(string rawConfigDir)
    {
        string raw = string.IsNullOrWhiteSpace(rawConfigDir)
            ? @"%LOCALAPPDATA%\WuWaClearView\cache"
            : rawConfigDir;
        return Environment.ExpandEnvironmentVariables(raw);
    }

    public static DiskCacheSummary ScanDiskCache(string rawConfigDir)
    {
        var summary = new DiskCacheSummary { CacheDir = ResolveCacheDirectory(rawConfigDir) };
        if (!Directory.Exists(summary.CacheDir)) return summary;

        long totalBytes = 0;
        foreach (var file in Directory.EnumerateFiles(summary.CacheDir, "*.wwcv"))
        {
            try
            {
                var fi = new FileInfo(file);
                summary.TotalFiles++;
                totalBytes += fi.Length;
                if (fi.Length > 44) summary.PatchedFiles++;
                else summary.NoMatchFiles++;
            }
            catch { }
        }
        summary.TotalSizeMb = Math.Round(totalBytes / (1024.0 * 1024.0), 2);
        return summary;
    }

    public static int ClearDiskCache(string rawConfigDir)
    {
        string dir = ResolveCacheDirectory(rawConfigDir);
        if (!Directory.Exists(dir)) return 0;
        int removed = 0;
        foreach (var file in Directory.EnumerateFiles(dir))
        {
            try
            {
                if (file.EndsWith(".wwcv", StringComparison.OrdinalIgnoreCase) ||
                    file.Contains(".wwcv.tmp.", StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(file);
                    removed++;
                }
            }
            catch { }
        }
        return removed;
    }

    public static HealthDiagSummary ReadDiagnostics(GameEnvironmentInfo env, string rawCacheDir)
    {
        var result = new HealthDiagSummary();

        // 1. 解析游戏目录 ReShade.log
        if (env.IsValid)
        {
            string logPath = Path.Combine(env.Win64Folder, "ReShade.log");
            if (File.Exists(logPath))
            {
                try
                {
                    result.LastLogTime = File.GetLastWriteTime(logPath).ToString("yyyy-MM-dd HH:mm:ss");
                    var lines = ReadAllLinesShared(logPath);
                    foreach (var line in lines)
                    {
                        if (line.Contains("Initializing crosire's ReShade", StringComparison.OrdinalIgnoreCase))
                            result.ReShadeLoadedOk = true;
                        if (line.Contains("loaded WuWaClearView DX12 runtime", StringComparison.OrdinalIgnoreCase))
                        {
                            result.AddonLoadedOk = true;
                            result.LoadedAddonVersionLine = line.Trim();
                        }
                        if (line.Contains("Running on ", StringComparison.OrdinalIgnoreCase))
                        {
                            int idx = line.IndexOf("Running on ", StringComparison.OrdinalIgnoreCase);
                            result.GpuInfoLine = line.Substring(idx + "Running on ".Length).Trim();
                        }
                    }
                    result.ReShadeLogTail = string.Join(Environment.NewLine, lines.TakeLast(28));
                }
                catch (Exception ex)
                {
                    result.ReShadeLogTail = $"读取 ReShade.log 失败：{ex.Message}";
                }
            }
        }

        // 2. 读取插件导出的 diagnostic_report.txt
        string cacheDir = ResolveCacheDirectory(rawCacheDir);
        string reportPath = Path.Combine(Directory.GetParent(cacheDir)?.FullName ?? cacheDir, "diagnostic_report.txt");
        if (File.Exists(reportPath))
        {
            try
            {
                result.RawDiagnosticReport = File.ReadAllText(reportPath, Encoding.UTF8);
            }
            catch { }
        }
        else
        {
            result.RawDiagnosticReport = "尚未导出过游戏内诊断报告。\n进入游戏后按 Home 打开 WuWaClearView 面板，点击「导出版本兼容诊断」即可生成详细报告。";
        }

        return result;
    }

    private static string[] ReadAllLinesShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sr = new StreamReader(fs, Encoding.UTF8);
        var list = new List<string>();
        while (!sr.EndOfStream)
        {
            var line = sr.ReadLine();
            if (line != null) list.Add(line);
        }
        return list.ToArray();
    }
}
