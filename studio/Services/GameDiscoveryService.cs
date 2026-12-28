using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace WuWaClearViewStudio.Services;

public sealed class GameEnvironmentInfo
{
    public bool IsValid { get; set; }
    public string RootFolder { get; set; } = "";
    public string GameFolder { get; set; } = "";
    public string Win64Folder { get; set; } = "";
    public string ClientExePath { get; set; } = "";
    public string LauncherExePath { get; set; } = "";
    public string EngineIniPath { get; set; } = "";
    public string RhiSettingPath { get; set; } = "";
    public string DetectedVersion { get; set; } = "未知";
    public string ClientTimestamp { get; set; } = "";
    public long ClientSizeBytes { get; set; }
    public bool IsDx12Mode { get; set; } = true;
    public bool IsGameRunning { get; set; }
    public bool VersionChangedSinceLastRun { get; set; }
    public string PreviousRecordedVersion { get; set; } = "";
}

public static class GameDiscoveryService
{
    public static string StudioDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WuWaClearViewStudio");

    private static string StateFilePath => Path.Combine(StudioDataDirectory, "studio_state.json");

    public static string AutoDetectGameRoot()
    {
        var saved = LoadSavedState();
        if (!string.IsNullOrWhiteSpace(saved.LastGameRoot) && TryResolve(saved.LastGameRoot).IsValid)
            return saved.LastGameRoot;

        // 1) 优先从 Windows 注册表卸载信息精准探测《鸣潮》安装目录
        foreach (var regPath in ProbeRegistryInstallPaths())
        {
            var resolved = TryResolve(regPath);
            if (resolved.IsValid) return resolved.RootFolder;
        }

        // 2) 全盘扫描全部本地固定磁盘的常见安装目录
        string[] subPatterns =
        {
            @"Wuthering Waves",
            @"鸣潮\Wuthering Waves",
            @"鸣潮",
            @"Games\Wuthering Waves",
            @"Games\鸣潮\Wuthering Waves",
            @"Program Files\Wuthering Waves",
            @"Program Files (x86)\Wuthering Waves",
            @"WeGameApps\rail_apps\鸣潮(2002137)",
            @"Epic Games\WutheringWaves",
        };

        try
        {
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
            {
                string root = drive.RootDirectory.FullName;
                foreach (var sub in subPatterns)
                {
                    string candidate = Path.Combine(root, sub);
                    var resolved = TryResolve(candidate);
                    if (resolved.IsValid) return resolved.RootFolder;
                }
            }
        }
        catch { }

        return "";
    }

    private static IEnumerable<string> ProbeRegistryInstallPaths()
    {
        var found = new List<string>();
        string[] uninstallKeys =
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        };

        foreach (var rootKey in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (var keyPath in uninstallKeys)
            {
                try
                {
                    using var parent = rootKey.OpenSubKey(keyPath);
                    if (parent == null) continue;
                    foreach (var subName in parent.GetSubKeyNames())
                    {
                        using var sub = parent.OpenSubKey(subName);
                        if (sub == null) continue;
                        string display = sub.GetValue("DisplayName")?.ToString() ?? "";
                        if (!display.Contains("Wuthering Waves", StringComparison.OrdinalIgnoreCase) &&
                            !display.Contains("鸣潮", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string? loc = sub.GetValue("InstallLocation")?.ToString();
                        if (!string.IsNullOrWhiteSpace(loc)) found.Add(loc.Trim('"'));

                        string? icon = sub.GetValue("DisplayIcon")?.ToString();
                        if (!string.IsNullOrWhiteSpace(icon))
                        {
                            string clean = icon.Split(',')[0].Trim('"');
                            string? dir = Path.GetDirectoryName(clean);
                            if (!string.IsNullOrWhiteSpace(dir)) found.Add(dir);
                        }
                    }
                }
                catch { }
            }
        }
        return found.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 支持用户选择外层启动器目录、Wuthering Waves Game 目录或 Win64 目录，自动归一化定位全部子路径。
    /// </summary>
    public static GameEnvironmentInfo TryResolve(string inputPath)
    {
        var info = new GameEnvironmentInfo();
        if (string.IsNullOrWhiteSpace(inputPath) || !Directory.Exists(inputPath))
            return info;

        string? gameFolder = null;
        string rootFolder = inputPath.TrimEnd('\\', '/');

        if (File.Exists(Path.Combine(rootFolder, "Client-Win64-Shipping.exe")))
        {
            var win64 = new DirectoryInfo(rootFolder);
            gameFolder = win64.Parent?.Parent?.Parent?.FullName;
            rootFolder = win64.Parent?.Parent?.Parent?.Parent?.FullName ?? rootFolder;
        }
        else if (File.Exists(Path.Combine(rootFolder, "Client", "Binaries", "Win64", "Client-Win64-Shipping.exe")))
        {
            gameFolder = rootFolder;
            var parent = Directory.GetParent(rootFolder)?.FullName;
            if (!string.IsNullOrEmpty(parent) && File.Exists(Path.Combine(parent, "launcher.exe")))
                rootFolder = parent;
        }
        else if (File.Exists(Path.Combine(rootFolder, "Wuthering Waves Game", "Client", "Binaries", "Win64", "Client-Win64-Shipping.exe")))
        {
            gameFolder = Path.Combine(rootFolder, "Wuthering Waves Game");
        }

        if (string.IsNullOrEmpty(gameFolder))
            return info;

        string win64Dir = Path.Combine(gameFolder, "Client", "Binaries", "Win64");
        string clientExe = Path.Combine(win64Dir, "Client-Win64-Shipping.exe");
        if (!File.Exists(clientExe))
            return info;

        info.IsValid = true;
        info.RootFolder = rootFolder;
        info.GameFolder = gameFolder;
        info.Win64Folder = win64Dir;
        info.ClientExePath = clientExe;
        info.EngineIniPath = Path.Combine(gameFolder, "Client", "Saved", "Config", "WindowsNoEditor", "Engine.ini");

        string outerLauncher = Path.Combine(rootFolder, "launcher.exe");
        info.LauncherExePath = File.Exists(outerLauncher)
            ? outerLauncher
            : Path.Combine(gameFolder, "Wuthering Waves.exe");

        // 识别游戏版本号（读取 launcherDownload\common 目录最高语义版本）
        string commonDir = Path.Combine(gameFolder, "launcherDownload", "common");
        if (Directory.Exists(commonDir))
        {
            var versions = Directory.GetDirectories(commonDir)
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => (Raw: n!, Parsed: Version.TryParse(n, out var v) ? v : new Version(0, 0)))
                .OrderByDescending(x => x.Parsed)
                .ToList();
            if (versions.Count > 0)
                info.DetectedVersion = versions[0].Raw;
        }

        var fi = new FileInfo(clientExe);
        info.ClientSizeBytes = fi.Length;
        info.ClientTimestamp = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm");

        // 检查 DirectX 12 模式（kr_game_cache\G152\RHI_setting.json 中 -dx11 set==0 表示 DX12）
        string rhiPath = Path.Combine(rootFolder, "kr_game_cache", "G152", "RHI_setting.json");
        info.RhiSettingPath = rhiPath;
        info.IsDx12Mode = true;
        if (File.Exists(rhiPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(rhiPath));
                if (doc.RootElement.TryGetProperty("cmdOption", out var opt) &&
                    doc.RootElement.TryGetProperty("set", out var setProp) &&
                    string.Equals(opt.GetString(), "-dx11", StringComparison.OrdinalIgnoreCase) &&
                    setProp.GetInt32() == 1)
                {
                    info.IsDx12Mode = false;
                }
            }
            catch
            {
                // 保持默认 true
            }
        }

        info.IsGameRunning = Process.GetProcessesByName("Client-Win64-Shipping").Length > 0;

        // 版本变动感知对比
        var state = LoadSavedState();
        if (!string.IsNullOrEmpty(state.LastClientFingerprint))
        {
            string currentFp = $"{info.DetectedVersion}|{info.ClientSizeBytes}|{info.ClientTimestamp}";
            if (currentFp != state.LastClientFingerprint)
            {
                info.VersionChangedSinceLastRun = true;
                info.PreviousRecordedVersion = state.LastVersion;
            }
        }

        return info;
    }

    public static bool ForceEnableDx12(GameEnvironmentInfo info)
    {
        if (string.IsNullOrEmpty(info.RhiSettingPath) || !File.Exists(info.RhiSettingPath))
            return false;
        try
        {
            var text = File.ReadAllText(info.RhiSettingPath);
            using var doc = JsonDocument.Parse(text);
            var dict = new Dictionary<string, object?>();
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Name == "set")
                    dict["set"] = 0;
                else
                    dict[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : (object?)p.Value.GetRawText();
            }
            // 安全写出标准 JSON
            string updated = "{\"cmdOption\":\"-dx11\",\"set\":0,\"type\":\"backupControl\"}";
            File.WriteAllText(info.RhiSettingPath, updated);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void SaveKnownGoodVersion(GameEnvironmentInfo info)
    {
        var state = LoadSavedState();
        state.LastGameRoot = info.RootFolder;
        state.LastVersion = info.DetectedVersion;
        state.LastClientFingerprint = $"{info.DetectedVersion}|{info.ClientSizeBytes}|{info.ClientTimestamp}";
        SaveState(state);
    }

    public static void SaveGameRootOnly(string root)
    {
        var state = LoadSavedState();
        state.LastGameRoot = root;
        SaveState(state);
    }

    private sealed class StudioState
    {
        public string LastGameRoot { get; set; } = "";
        public string LastVersion { get; set; } = "";
        public string LastClientFingerprint { get; set; } = "";
    }

    private static StudioState LoadSavedState()
    {
        try
        {
            if (File.Exists(StateFilePath))
            {
                return JsonSerializer.Deserialize<StudioState>(File.ReadAllText(StateFilePath)) ?? new StudioState();
            }
        }
        catch { }
        return new StudioState();
    }

    private static void SaveState(StudioState state)
    {
        try
        {
            Directory.CreateDirectory(StudioDataDirectory);
            File.WriteAllText(StateFilePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
