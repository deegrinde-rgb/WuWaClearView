using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace WuWaClearViewStudio.Services;

public enum ComponentSyncStatus
{
    Missing,
    Outdated,
    Synced,
    AutoDownloadReady,
    BundleMissing
}

public sealed class ComponentCheckItem
{
    public string DisplayName { get; set; } = "";
    public string FileName { get; set; } = "";
    public ComponentSyncStatus Status { get; set; }
    public string StatusText => Status switch
    {
        ComponentSyncStatus.Synced => "已安装最新",
        ComponentSyncStatus.Outdated => "有新版可更新",
        ComponentSyncStatus.Missing => "未安装",
        ComponentSyncStatus.AutoDownloadReady => "安装时自动获取官方版",
        ComponentSyncStatus.BundleMissing => "内置载荷缺失",
        _ => "未知"
    };
}

public sealed class DeploymentSummary
{
    public bool IsDeployed { get; set; }
    public bool IsPausedInVault { get; set; }
    public bool AllSynced { get; set; }
    public List<ComponentCheckItem> Components { get; } = new();
}

public sealed class ClearViewConfigModel
{
    public int AntiFadeMode { get; set; } = 1;           // 0=Off, 1=FullSolid, 2=SoftAntiClip
    public bool EnableSoftMode { get; set; } = true;
    public bool AutoMenuSuspend { get; set; } = true;
    public bool PreserveZeroHide { get; set; } = false;
    public bool HideUID { get; set; } = false;
    public bool HideUnderwaterDistortion { get; set; } = false;
    public bool EnableDiskCache { get; set; } = true;
    public string CacheDirectory { get; set; } = @"%LOCALAPPDATA%\WuWaClearView\cache";
    public bool EnableHotkeys { get; set; } = true;
    public int PhotoModeVK { get; set; } = 0x77;          // F8
    public int CycleAntiFadeVK { get; set; } = 0x78;      // F9
    public int ToggleUidVK { get; set; } = 0x79;          // F10
    public int ToggleUnderwaterVK { get; set; } = 0x76;   // F7
    public bool ShowToast { get; set; } = true;
    public bool ChineseUI { get; set; } = true;
}

public sealed class VisualSettingsModel
{
    public bool ReShadeChineseMode { get; set; } = true;
    public int ReShadeOverlayKey { get; set; } = 36;      // VK_HOME
    public bool ShowFpsCounter { get; set; } = false;
    public bool EnableClearSharpen { get; set; } = false;
    public double SharpenStrength { get; set; } = 0.35;
    public bool EnableClearClarity { get; set; } = false;
    public double ClarityStrength { get; set; } = 0.22;
    public double VibranceBoost { get; set; } = 0.10;
    public bool DisableMotionBlur { get; set; } = false;
    public bool DisableChromaticAberration { get; set; } = false;
    public bool ForceAniso16x { get; set; } = true;
}

/// <summary>
/// 一体化运行时载荷管理：将 ReShade Add-on 核心 (dxgi.dll) 与 WuWaClearView 插件、
/// DXC 运行时、自研轻量画质滤镜作为统一整体进行原子部署、隔离暂停、纯净卸载与配置同步。
/// </summary>
public sealed class RuntimeBundleService
{
    private const string FallbackReShadeAddonUrl = "https://reshade.me/downloads/ReShade_Setup_6.9.1_Addon.exe";
    private static readonly HttpClient SharedHttp = CreateHttpClient();

    public string RuntimeBundleDir { get; }
    public string ShadersSourceDir { get; }
    public string VendorCacheDir { get; }
    public string PauseVaultDir { get; }
    public string EngineBackupPath { get; }
    public bool IsSingleFileEmbeddedMode { get; }

    private static readonly (string Display, string FileName)[] CoreBinaries =
    {
        ("ReShade Add-on 核心宿主", "dxgi.dll"),
        ("鸣潮视角反虚化 DX12 插件", "WuWaClearView.addon64"),
        ("DXC 着色器编解码引擎", "WuWaClearView.dxcompiler.dll"),
    };

    private static readonly string[] OptionalDocs =
    {
        "LICENSE", "NOTICE", "LICENSE-LLVM.txt", "LICENSE-MIT.txt", "LICENSE-MS.txt"
    };

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WuWaClearView-Installer/1.2.0");
        return client;
    }

    public RuntimeBundleService()
    {
        string exeDir = AppContext.BaseDirectory;
        string localRuntime = Path.Combine(exeDir, "runtime");
        VendorCacheDir = Path.Combine(GameDiscoveryService.StudioDataDirectory, "vendor");
        PauseVaultDir = Path.Combine(GameDiscoveryService.StudioDataDirectory, "pause_vault");
        EngineBackupPath = Path.Combine(GameDiscoveryService.StudioDataDirectory, "Engine.ini.backup");

        bool hasEmbedded = Assembly.GetExecutingAssembly()
            .GetManifestResourceNames()
            .Any(n => n.Equals("Payload/WuWaClearView.addon64", StringComparison.OrdinalIgnoreCase));

        if (File.Exists(Path.Combine(localRuntime, "WuWaClearView.addon64")))
        {
            RuntimeBundleDir = localRuntime;
            IsSingleFileEmbeddedMode = false;
        }
        else if (hasEmbedded)
        {
            RuntimeBundleDir = Path.Combine(GameDiscoveryService.StudioDataDirectory, "runtime");
            IsSingleFileEmbeddedMode = true;
            EnsureEmbeddedPayloadExtracted();
        }
        else
        {
            RuntimeBundleDir = localRuntime;
            IsSingleFileEmbeddedMode = false;
        }

        ShadersSourceDir = Path.Combine(RuntimeBundleDir, "shaders");
        SyncCachedReShadeIfPresent();
    }

    private void EnsureEmbeddedPayloadExtracted()
    {
        Directory.CreateDirectory(RuntimeBundleDir);
        Directory.CreateDirectory(Path.Combine(RuntimeBundleDir, "shaders"));
        var asm = Assembly.GetExecutingAssembly();
        foreach (var resName in asm.GetManifestResourceNames())
        {
            if (!resName.StartsWith("Payload/", StringComparison.Ordinal)) continue;
            string relPath = resName.Substring("Payload/".Length).Replace('/', Path.DirectorySeparatorChar);
            string dstPath = Path.Combine(RuntimeBundleDir, relPath);
            string? dir = Path.GetDirectoryName(dstPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using var stream = asm.GetManifestResourceStream(resName);
            if (stream == null) continue;

            // 仅当目标缺失或字节数/哈希变化时写出，保持零多余 I/O
            bool needWrite = !File.Exists(dstPath) || new FileInfo(dstPath).Length != stream.Length;
            if (!needWrite)
            {
                using var sha = SHA256.Create();
                byte[] resHash = sha.ComputeHash(stream);
                stream.Position = 0;
                using var fsRead = File.OpenRead(dstPath);
                byte[] fileHash = sha.ComputeHash(fsRead);
                needWrite = !resHash.SequenceEqual(fileHash);
            }
            if (needWrite)
            {
                stream.Position = 0;
                using var fs = File.Create(dstPath);
                stream.CopyTo(fs);
            }
        }
    }

    private void SyncCachedReShadeIfPresent()
    {
        try
        {
            string runtimeDxgi = Path.Combine(RuntimeBundleDir, "dxgi.dll");
            string cachedDxgi = Path.Combine(VendorCacheDir, "dxgi.dll");
            if (!File.Exists(runtimeDxgi) && File.Exists(cachedDxgi))
            {
                Directory.CreateDirectory(RuntimeBundleDir);
                File.Copy(cachedDxgi, runtimeDxgi, overwrite: true);
            }
        }
        catch { }
    }

    public string? FindAvailableReShadeDxgi(GameEnvironmentInfo? env = null)
    {
        string runtimeDxgi = Path.Combine(RuntimeBundleDir, "dxgi.dll");
        if (File.Exists(runtimeDxgi)) return runtimeDxgi;
        string cachedDxgi = Path.Combine(VendorCacheDir, "dxgi.dll");
        if (File.Exists(cachedDxgi)) return cachedDxgi;
        if (env != null && env.IsValid)
        {
            string gameDxgi = Path.Combine(env.Win64Folder, "dxgi.dll");
            if (File.Exists(gameDxgi) && IsValidPe64Dll(gameDxgi)) return gameDxgi;
        }
        return null;
    }

    /// <summary>
    /// 零门槛自动从官方 reshade.me 获取最新 Full Add-on Support 版本并无损提取官方签名的 ReShade64.dll。
    /// </summary>
    public async Task<(bool Ok, string Message)> EnsureOfficialReShadeAsync(
        GameEnvironmentInfo env,
        IProgress<(int Percent, string Status)>? progress = null,
        CancellationToken ct = default)
    {
        string runtimeDxgi = Path.Combine(RuntimeBundleDir, "dxgi.dll");
        string? existing = FindAvailableReShadeDxgi(env);
        if (existing != null)
        {
            Directory.CreateDirectory(RuntimeBundleDir);
            if (!string.Equals(existing, runtimeDxgi, StringComparison.OrdinalIgnoreCase))
                File.Copy(existing, runtimeDxgi, overwrite: true);
            return (true, "已就绪本地官方 ReShade 核心");
        }

        try
        {
            progress?.Report((8, "正在连接 ReShade 官网解析最新 Full Add-on 版本..."));
            string downloadUrl = FallbackReShadeAddonUrl;
            try
            {
                string html = await SharedHttp.GetStringAsync("https://reshade.me/", ct);
                var m = Regex.Match(html, @"downloads/ReShade_Setup_[0-9\.]+_Addon\.exe", RegexOptions.IgnoreCase);
                if (m.Success)
                    downloadUrl = "https://reshade.me/" + m.Value;
            }
            catch
            {
                // 首页解析超时时自动回退至已知官方直链
            }

            Directory.CreateDirectory(VendorCacheDir);
            string tempInstaller = Path.Combine(VendorCacheDir, "ReShade_Setup_Addon.tmp.exe");

            progress?.Report((15, $"正在下载官方 ReShade Add-on 安装包 ({Path.GetFileName(downloadUrl)})..."));
            using (var resp = await SharedHttp.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? -1;
                await using var netStream = await resp.Content.ReadAsStreamAsync(ct);
                await using var fileStream = File.Create(tempInstaller);
                var buffer = new byte[65536];
                long readTotal = 0;
                int read;
                while ((read = await netStream.ReadAsync(buffer, ct)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
                    readTotal += read;
                    if (total > 0)
                    {
                        int pct = 15 + (int)(readTotal * 65 / total);
                        progress?.Report((pct, $"正在自动下载官方 ReShade 核心：{readTotal / 1024.0 / 1024.0:F1} / {total / 1024.0 / 1024.0:F1} MB"));
                    }
                }
            }

            progress?.Report((84, "正在无损提取官方签名 ReShade64.dll → dxgi.dll..."));
            string cachedDxgi = Path.Combine(VendorCacheDir, "dxgi.dll");
            var (extractOk, extractMsg) = ExtractReShade64FromOfficialExe(tempInstaller, cachedDxgi);
            try { File.Delete(tempInstaller); } catch { }

            if (!extractOk)
                return (false, extractMsg);

            Directory.CreateDirectory(RuntimeBundleDir);
            File.Copy(cachedDxgi, runtimeDxgi, overwrite: true);
            progress?.Report((90, "官方 ReShade Add-on 核心已准备完成！"));
            return (true, "已自动获取并提取官方 ReShade Add-on 核心");
        }
        catch (Exception ex)
        {
            return (false, $"自动获取 ReShade 官网核心失败（{ex.Message}）。可检查网络，或点击「手动导入 ReShade」选择本地 dxgi.dll / ReShade_Setup_*_Addon.exe。");
        }
    }

    /// <summary>
    /// 支持离线导入用户手动准备的 dxgi.dll 或官方 ReShade_Setup_*_Addon.exe。
    /// </summary>
    public (bool Ok, string Message) ImportLocalReShadeFile(string filePath)
    {
        if (!File.Exists(filePath)) return (false, "所选文件不存在。");
        try
        {
            Directory.CreateDirectory(VendorCacheDir);
            Directory.CreateDirectory(RuntimeBundleDir);
            string cachedDxgi = Path.Combine(VendorCacheDir, "dxgi.dll");
            string runtimeDxgi = Path.Combine(RuntimeBundleDir, "dxgi.dll");

            if (filePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                var (ok, msg) = ExtractReShade64FromOfficialExe(filePath, cachedDxgi);
                if (!ok) return (false, msg);
            }
            else if (IsValidPe64Dll(filePath))
            {
                File.Copy(filePath, cachedDxgi, overwrite: true);
            }
            else
            {
                return (false, "所选文件不是有效的 64 位 ReShade DLL 或官方安装包。");
            }

            File.Copy(cachedDxgi, runtimeDxgi, overwrite: true);
            return (true, "已成功导入官方 ReShade Add-on 核心，现在可直接点击「一键安装并生效」！ ");
        }
        catch (Exception ex)
        {
            return (false, $"导入失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 依据标准 ZIP EOCD (PK\x05\x06) 反向定位自解压偏移，纯 .NET 原生无损提取 ReShade64.dll。
    /// </summary>
    public static (bool Ok, string Message) ExtractReShade64FromOfficialExe(string installerExePath, string outputDllPath)
    {
        byte[] bytes = File.ReadAllBytes(installerExePath);
        int minSearch = Math.Max(0, bytes.Length - 65557);
        int eocd = -1;
        for (int i = bytes.Length - 22; i >= minSearch; i--)
        {
            if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 0x05 && bytes[i + 3] == 0x06)
            {
                eocd = i;
                break;
            }
        }
        if (eocd < 0)
            return (false, "所选 ReShade 安装包中未找到有效内嵌归档结构。");

        uint cdSize = BitConverter.ToUInt32(bytes, eocd + 12);
        uint cdOffset = BitConverter.ToUInt32(bytes, eocd + 16);
        long zipStart = eocd - (long)cdSize - cdOffset;
        if (zipStart < 0 || zipStart >= bytes.Length)
            return (false, "ReShade 自解压归档偏移校验失败。");

        using var ms = new MemoryStream(bytes, (int)zipStart, bytes.Length - (int)zipStart, writable: false);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        var entry = zip.Entries.FirstOrDefault(e =>
            e.FullName.Equals("ReShade64.dll", StringComparison.OrdinalIgnoreCase) ||
            e.Name.Equals("ReShade64.dll", StringComparison.OrdinalIgnoreCase));
        if (entry == null)
            return (false, "安装包中未找到 ReShade64.dll，请确认使用官方 Windows 安装包。");

        string tempOut = outputDllPath + ".tmp";
        using (var src = entry.Open())
        using (var dst = File.Create(tempOut))
        {
            src.CopyTo(dst);
        }
        if (!IsValidPe64Dll(tempOut))
        {
            try { File.Delete(tempOut); } catch { }
            return (false, "提取出的 ReShade64.dll 校验未通过。");
        }
        File.Move(tempOut, outputDllPath, overwrite: true);
        return (true, "提取成功");
    }

    private static bool IsValidPe64Dll(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            if (fs.Length < 4096) return false;
            var hdr = new byte[64];
            if (fs.Read(hdr, 0, 64) != 64) return false;
            if (hdr[0] != (byte)'M' || hdr[1] != (byte)'Z') return false;
            int peOffset = BitConverter.ToInt32(hdr, 60);
            if (peOffset < 64 || peOffset + 6 > fs.Length) return false;
            fs.Position = peOffset;
            var pe = new byte[6];
            if (fs.Read(pe, 0, 6) != 6) return false;
            // PE\0\0 + Machine AMD64 (0x8664)
            return pe[0] == (byte)'P' && pe[1] == (byte)'E' && pe[2] == 0 && pe[3] == 0 &&
                   BitConverter.ToUInt16(pe, 4) == 0x8664;
        }
        catch
        {
            return false;
        }
    }

    public DeploymentSummary InspectDeployment(GameEnvironmentInfo env)
    {
        var summary = new DeploymentSummary();
        summary.IsPausedInVault = File.Exists(Path.Combine(PauseVaultDir, "dxgi.dll")) &&
                                  File.Exists(Path.Combine(PauseVaultDir, "WuWaClearView.addon64"));

        if (!env.IsValid) return summary;

        int syncedCount = 0;
        int presentCount = 0;
        foreach (var (display, fileName) in CoreBinaries)
        {
            string src = Path.Combine(RuntimeBundleDir, fileName);
            string dst = Path.Combine(env.Win64Folder, fileName);
            var item = new ComponentCheckItem { DisplayName = display, FileName = fileName };

            if (!File.Exists(src))
            {
                if (fileName.Equals("dxgi.dll", StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(dst) && IsValidPe64Dll(dst))
                    {
                        presentCount++;
                        syncedCount++;
                        item.Status = ComponentSyncStatus.Synced;
                    }
                    else
                    {
                        item.Status = ComponentSyncStatus.AutoDownloadReady;
                    }
                }
                else
                {
                    item.Status = ComponentSyncStatus.BundleMissing;
                }
            }
            else if (!File.Exists(dst))
            {
                item.Status = ComponentSyncStatus.Missing;
            }
            else
            {
                presentCount++;
                if (FilesEqualSha256(src, dst))
                {
                    item.Status = ComponentSyncStatus.Synced;
                    syncedCount++;
                }
                else
                {
                    item.Status = ComponentSyncStatus.Outdated;
                }
            }
            summary.Components.Add(item);
        }

        // 检查配置文件
        string iniDst = Path.Combine(env.Win64Folder, "WuWaClearView.ini");
        summary.Components.Add(new ComponentCheckItem
        {
            DisplayName = "插件配置文件",
            FileName = "WuWaClearView.ini",
            Status = File.Exists(iniDst) ? ComponentSyncStatus.Synced : ComponentSyncStatus.Missing
        });

        summary.IsDeployed = presentCount == CoreBinaries.Length;
        summary.AllSynced = syncedCount == CoreBinaries.Length && File.Exists(iniDst);
        return summary;
    }

    public async Task<(bool Ok, string Message)> DeployAllAsync(
        GameEnvironmentInfo env,
        ClearViewConfigModel cfg,
        VisualSettingsModel visuals,
        IProgress<(int Percent, string Status)>? progress = null,
        CancellationToken ct = default)
    {
        if (!env.IsValid) return (false, "游戏路径无效，请先选择正确的《鸣潮》目录。");
        if (env.IsGameRunning) return (false, "检测到《鸣潮》正在运行，请先完全退出游戏后再执行安装。");

        // 1) 自动确保原生 DirectX 12 模式开启
        if (!env.IsDx12Mode)
        {
            progress?.Report((5, "检测到游戏处于 DX11 模式，正在自动切换回原生 DirectX 12..."));
            GameDiscoveryService.ForceEnableDx12(env);
        }

        // 2) 自动确保官方 ReShade Add-on 核心就绪
        var (rsOk, rsMsg) = await EnsureOfficialReShadeAsync(env, progress, ct);
        if (!rsOk) return (false, rsMsg);

        progress?.Report((94, "正在同步插件、DXC 引擎、中文化配置与自研滤镜..."));
        var result = DeployAll(env, cfg, visuals);
        if (result.Ok) progress?.Report((100, "安装完成！"));
        return result;
    }

    public (bool Ok, string Message) DeployAll(GameEnvironmentInfo env, ClearViewConfigModel cfg, VisualSettingsModel visuals)
    {
        if (!env.IsValid) return (false, "游戏路径无效，请先选择正确的《鸣潮》目录。");
        if (env.IsGameRunning) return (false, "检测到《鸣潮》正在运行，请先完全退出游戏后再执行部署或同步。");

        foreach (var (_, fileName) in CoreBinaries)
        {
            string src = Path.Combine(RuntimeBundleDir, fileName);
            if (!File.Exists(src))
                return (false, $"软件内置运行时缺失关键文件：{fileName}（目录：{RuntimeBundleDir}）");
        }

        try
        {
            // 清理可能冲突的旧版 WuwaTFR 文件
            foreach (var legacy in new[] { "WuwaTFR.addon64", "WuwaTFR.dxcompiler.dll", "WuwaTFR.ini" })
            {
                string legacyPath = Path.Combine(env.Win64Folder, legacy);
                if (File.Exists(legacyPath)) File.Delete(legacyPath);
            }

            // 部署核心二进制
            foreach (var (_, fileName) in CoreBinaries)
            {
                File.Copy(Path.Combine(RuntimeBundleDir, fileName),
                    Path.Combine(env.Win64Folder, fileName), overwrite: true);
            }

            // 复制开源许可证与声明
            foreach (var doc in OptionalDocs)
            {
                string src = Path.Combine(RuntimeBundleDir, doc);
                if (File.Exists(src))
                    File.Copy(src, Path.Combine(env.Win64Folder, doc), overwrite: true);
            }

            // 若原本没有 WuWaClearView.ini，从内置模板初始化再写入用户配置
            string iniPath = Path.Combine(env.Win64Folder, "WuWaClearView.ini");
            string iniTemplate = Path.Combine(RuntimeBundleDir, "WuWaClearView.ini");
            if (!File.Exists(iniPath) && File.Exists(iniTemplate))
                File.Copy(iniTemplate, iniPath, overwrite: true);

            SaveClearViewConfig(env, cfg);

            // 初始化或更新 ReShade.ini 与内置画质滤镜
            string reshadeIni = Path.Combine(env.Win64Folder, "ReShade.ini");
            string reshadeTemplate = Path.Combine(RuntimeBundleDir, "ReShade.ini");
            if (!File.Exists(reshadeIni) && File.Exists(reshadeTemplate))
                File.Copy(reshadeTemplate, reshadeIni, overwrite: true);

            ApplyVisualAndReShadeSettings(env, visuals);

            // 若有暂停隔离舱残余则清空
            if (Directory.Exists(PauseVaultDir))
                Directory.Delete(PauseVaultDir, recursive: true);

            GameDiscoveryService.SaveKnownGoodVersion(env);
            return (true, "一键部署完成！ReShade Add-on 核心、WuWaClearView 插件与全部偏好设置已同步到位。");
        }
        catch (Exception ex)
        {
            return (false, $"部署失败：{ex.Message}");
        }
    }

    public (bool Ok, string Message) PauseToCleanVanilla(GameEnvironmentInfo env)
    {
        if (!env.IsValid) return (false, "游戏路径无效。");
        if (env.IsGameRunning) return (false, "请先关闭正在运行的《鸣潮》再切换纯净模式。");

        try
        {
            Directory.CreateDirectory(PauseVaultDir);
            string[] toVault =
            {
                "dxgi.dll", "WuWaClearView.addon64", "WuWaClearView.dxcompiler.dll",
                "WuWaClearView.ini", "ReShade.ini", "ReShadePreset.ini"
            };
            int moved = 0;
            foreach (var f in toVault)
            {
                string src = Path.Combine(env.Win64Folder, f);
                if (File.Exists(src))
                {
                    File.Copy(src, Path.Combine(PauseVaultDir, f), overwrite: true);
                    File.Delete(src);
                    moved++;
                }
            }
            if (moved == 0) return (false, "游戏目录当前已是纯净状态，无需暂停。");
            return (true, $"已将 {moved} 个运行文件安全移入隔离舱，游戏目录现已恢复 100% 纯净原版！随时可一键恢复。");
        }
        catch (Exception ex)
        {
            return (false, $"暂停切换失败：{ex.Message}");
        }
    }

    public (bool Ok, string Message) ResumeFromVault(GameEnvironmentInfo env)
    {
        if (!env.IsValid) return (false, "游戏路径无效。");
        if (env.IsGameRunning) return (false, "请先关闭正在运行的《鸣潮》再恢复增强模式。");
        if (!Directory.Exists(PauseVaultDir)) return (false, "隔离舱中无已暂停的备份文件，请直接点击「一键部署」。");

        try
        {
            int restored = 0;
            foreach (var file in Directory.GetFiles(PauseVaultDir))
            {
                string name = Path.GetFileName(file);
                File.Copy(file, Path.Combine(env.Win64Folder, name), overwrite: true);
                restored++;
            }
            Directory.Delete(PauseVaultDir, recursive: true);
            return (true, $"已从隔离舱无损恢复 {restored} 个文件，全部增强功能与个人配置已重新启用！");
        }
        catch (Exception ex)
        {
            return (false, $"恢复失败：{ex.Message}");
        }
    }

    public (bool Ok, string Message) CleanUninstall(GameEnvironmentInfo env)
    {
        if (!env.IsValid) return (false, "游戏路径无效。");
        if (env.IsGameRunning) return (false, "请先关闭正在运行的《鸣潮》再执行卸载。");

        try
        {
            string[] files =
            {
                "dxgi.dll", "ReShade.ini", "ReShadePreset.ini", "ReShade.log", "ReShade.log1",
                "WuWaClearView.addon64", "WuWaClearView.dxcompiler.dll", "WuWaClearView.ini",
                "WuwaTFR.addon64", "WuwaTFR.dxcompiler.dll", "WuwaTFR.ini",
                "LICENSE", "NOTICE", "LICENSE-LLVM.txt", "LICENSE-MIT.txt", "LICENSE-MS.txt"
            };
            int deleted = 0;
            foreach (var f in files)
            {
                string p = Path.Combine(env.Win64Folder, f);
                if (File.Exists(p)) { File.Delete(p); deleted++; }
            }
            string shadersDir = Path.Combine(env.Win64Folder, "reshade-shaders");
            if (Directory.Exists(shadersDir))
            {
                foreach (var fx in new[] { "WuWa_ClearSharpen.fx", "WuWa_ClearClarity.fx" })
                {
                    string fxPath = Path.Combine(shadersDir, "Shaders", fx);
                    if (File.Exists(fxPath)) { File.Delete(fxPath); deleted++; }
                }
            }
            if (Directory.Exists(PauseVaultDir))
                Directory.Delete(PauseVaultDir, recursive: true);

            return (true, $"纯净卸载完成！已清理 {deleted} 个关联文件，游戏本体未受任何改动。");
        }
        catch (Exception ex)
        {
            return (false, $"卸载失败：{ex.Message}");
        }
    }

    public ClearViewConfigModel LoadClearViewConfig(GameEnvironmentInfo env)
    {
        var model = new ClearViewConfigModel();
        string path = env.IsValid && File.Exists(Path.Combine(env.Win64Folder, "WuWaClearView.ini"))
            ? Path.Combine(env.Win64Folder, "WuWaClearView.ini")
            : Path.Combine(RuntimeBundleDir, "WuWaClearView.ini");

        if (!File.Exists(path)) return model;

        model.AntiFadeMode = IniFileService.ReadInt(path, "General", "AntiFadeMode", 1);
        model.EnableSoftMode = IniFileService.ReadBool(path, "General", "EnableSoftMode", true);
        model.AutoMenuSuspend = IniFileService.ReadBool(path, "General", "AutoMenuSuspend", true);
        model.PreserveZeroHide = IniFileService.ReadBool(path, "General", "PreserveZeroHide", false);
        model.HideUID = IniFileService.ReadBool(path, "General", "HideUID", false);
        model.HideUnderwaterDistortion = IniFileService.ReadBool(path, "General", "HideUnderwaterDistortion", false);

        model.EnableDiskCache = IniFileService.ReadBool(path, "Cache", "EnableDiskCache", true);
        model.CacheDirectory = IniFileService.ReadValue(path, "Cache", "CacheDirectory", @"%LOCALAPPDATA%\WuWaClearView\cache");

        model.EnableHotkeys = IniFileService.ReadBool(path, "Hotkeys", "EnableHotkeys", true);
        model.PhotoModeVK = IniFileService.ReadInt(path, "Hotkeys", "PhotoModeVK", 0x77);
        model.CycleAntiFadeVK = IniFileService.ReadInt(path, "Hotkeys", "CycleAntiFadeVK", 0x78);
        model.ToggleUidVK = IniFileService.ReadInt(path, "Hotkeys", "ToggleUidVK", 0x79);
        model.ToggleUnderwaterVK = IniFileService.ReadInt(path, "Hotkeys", "ToggleUnderwaterVK", 0x76);

        model.ShowToast = IniFileService.ReadBool(path, "UI", "ShowToast", true);
        model.ChineseUI = IniFileService.ReadBool(path, "UI", "ChineseUI", true);
        return model;
    }

    public void SaveClearViewConfig(GameEnvironmentInfo env, ClearViewConfigModel m)
    {
        if (!env.IsValid) return;
        string path = Path.Combine(env.Win64Folder, "WuWaClearView.ini");
        if (!File.Exists(path) && File.Exists(Path.Combine(RuntimeBundleDir, "WuWaClearView.ini")))
            File.Copy(Path.Combine(RuntimeBundleDir, "WuWaClearView.ini"), path, true);

        IniFileService.WriteValue(path, "General", "AntiFadeMode", m.AntiFadeMode.ToString());
        IniFileService.WriteValue(path, "General", "EnableSoftMode", m.EnableSoftMode ? "1" : "0");
        IniFileService.WriteValue(path, "General", "AutoMenuSuspend", m.AutoMenuSuspend ? "1" : "0");
        IniFileService.WriteValue(path, "General", "PreserveZeroHide", m.PreserveZeroHide ? "1" : "0");
        IniFileService.WriteValue(path, "General", "HideUID", m.HideUID ? "1" : "0");
        IniFileService.WriteValue(path, "General", "HideUnderwaterDistortion", m.HideUnderwaterDistortion ? "1" : "0");

        IniFileService.WriteValue(path, "Cache", "EnableDiskCache", m.EnableDiskCache ? "1" : "0");
        IniFileService.WriteValue(path, "Cache", "CacheDirectory", m.CacheDirectory);

        IniFileService.WriteValue(path, "Hotkeys", "EnableHotkeys", m.EnableHotkeys ? "1" : "0");
        IniFileService.WriteValue(path, "Hotkeys", "PhotoModeVK", m.PhotoModeVK.ToString());
        IniFileService.WriteValue(path, "Hotkeys", "CycleAntiFadeVK", m.CycleAntiFadeVK.ToString());
        IniFileService.WriteValue(path, "Hotkeys", "ToggleUidVK", m.ToggleUidVK.ToString());
        IniFileService.WriteValue(path, "Hotkeys", "ToggleUnderwaterVK", m.ToggleUnderwaterVK.ToString());

        IniFileService.WriteValue(path, "UI", "ShowToast", m.ShowToast ? "1" : "0");
        IniFileService.WriteValue(path, "UI", "ChineseUI", m.ChineseUI ? "1" : "0");
    }

    public VisualSettingsModel LoadVisualSettings(GameEnvironmentInfo env)
    {
        var v = new VisualSettingsModel();
        if (!env.IsValid) return v;

        string reshadeIni = Path.Combine(env.Win64Folder, "ReShade.ini");
        if (File.Exists(reshadeIni))
        {
            string lang = IniFileService.ReadValue(reshadeIni, "OVERLAY", "Language", "");
            v.ReShadeChineseMode = lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

            string keyRaw = IniFileService.ReadValue(reshadeIni, "INPUT", "KeyOverlay", "36,0,0,0");
            var firstPart = keyRaw.Split(',')[0];
            if (int.TryParse(firstPart, out int vk) && vk > 0) v.ReShadeOverlayKey = vk;

            v.ShowFpsCounter = IniFileService.ReadInt(reshadeIni, "OVERLAY", "ShowFPS", 0) != 0;
        }

        string presetIni = Path.Combine(env.Win64Folder, "ReShadePreset.ini");
        if (File.Exists(presetIni))
        {
            string techs = IniFileService.ReadValue(presetIni, "", "Techniques", "");
            // ReShadePreset.ini 顶层无节名，直接逐行扫
            foreach (var raw in File.ReadAllLines(presetIni))
            {
                var line = raw.Trim();
                if (line.StartsWith("Techniques=", StringComparison.OrdinalIgnoreCase))
                {
                    techs = line.Substring("Techniques=".Length);
                    break;
                }
            }
            v.EnableClearSharpen = techs.Contains("WuWa_ClearSharpen", StringComparison.OrdinalIgnoreCase);
            v.EnableClearClarity = techs.Contains("WuWa_ClearClarity", StringComparison.OrdinalIgnoreCase);
            v.SharpenStrength = IniFileService.ReadDouble(presetIni, "WuWa_ClearSharpen.fx", "Sharpness", 0.35);
            v.ClarityStrength = IniFileService.ReadDouble(presetIni, "WuWa_ClearClarity.fx", "ClarityStrength", 0.22);
            v.VibranceBoost = IniFileService.ReadDouble(presetIni, "WuWa_ClearClarity.fx", "VibranceBoost", 0.10);
        }

        if (File.Exists(env.EngineIniPath))
        {
            v.DisableMotionBlur = IniFileService.ReadValue(env.EngineIniPath, "/Script/Engine.RendererSettings", "r.DefaultFeature.MotionBlur", "") == "0";
            v.DisableChromaticAberration = IniFileService.ReadValue(env.EngineIniPath, "/Script/Engine.RendererSettings", "r.SceneColorFringeQuality", "") == "0";
            v.ForceAniso16x = IniFileService.ReadValue(env.EngineIniPath, "/Script/Engine.RendererSettings", "r.MaxAnisotropy", "16") == "16";
        }
        return v;
    }

    public (bool Ok, string Message) ApplyVisualAndReShadeSettings(GameEnvironmentInfo env, VisualSettingsModel v)
    {
        if (!env.IsValid) return (false, "游戏路径无效。");

        try
        {
            string reshadeIni = Path.Combine(env.Win64Folder, "ReShade.ini");
            if (!File.Exists(reshadeIni) && File.Exists(Path.Combine(RuntimeBundleDir, "ReShade.ini")))
                File.Copy(Path.Combine(RuntimeBundleDir, "ReShade.ini"), reshadeIni, true);

            // 1. 配置 ReShade 原生简体中文 + 微软雅黑字体（完美解决中文字体变方块问题）
            IniFileService.WriteValue(reshadeIni, "OVERLAY", "Language", v.ReShadeChineseMode ? "zh-CN" : "en-US");
            IniFileService.WriteValue(reshadeIni, "OVERLAY", "ShowFPS", v.ShowFpsCounter ? "1" : "0");
            IniFileService.WriteValue(reshadeIni, "INPUT", "KeyOverlay", $"{v.ReShadeOverlayKey},0,0,0");

            string msyhPath = @"C:\Windows\Fonts\msyh.ttc";
            if (v.ReShadeChineseMode && File.Exists(msyhPath))
            {
                IniFileService.WriteValue(reshadeIni, "STYLE", "Font", msyhPath);
                IniFileService.WriteValue(reshadeIni, "STYLE", "EditorFont", msyhPath);
                IniFileService.WriteValue(reshadeIni, "STYLE", "FontSize", "16.000000");
            }
            else if (!v.ReShadeChineseMode)
            {
                IniFileService.WriteValue(reshadeIni, "STYLE", "Font", "");
                IniFileService.WriteValue(reshadeIni, "STYLE", "EditorFont", "");
            }

            // 同步插件自身 ChineseUI 开关，保持界面语言一致
            string pluginIni = Path.Combine(env.Win64Folder, "WuWaClearView.ini");
            if (File.Exists(pluginIni))
                IniFileService.WriteValue(pluginIni, "UI", "ChineseUI", v.ReShadeChineseMode ? "1" : "0");

            // 2. 部署自研轻量 .fx 滤镜并写入 ReShadePreset.ini
            string targetShadersDir = Path.Combine(env.Win64Folder, "reshade-shaders", "Shaders");
            Directory.CreateDirectory(targetShadersDir);
            foreach (var fx in new[] { "WuWa_ClearSharpen.fx", "WuWa_ClearClarity.fx" })
            {
                string srcFx = Path.Combine(ShadersSourceDir, fx);
                if (File.Exists(srcFx))
                    File.Copy(srcFx, Path.Combine(targetShadersDir, fx), overwrite: true);
            }

            IniFileService.WriteValue(reshadeIni, "GENERAL", "EffectSearchPaths", @".\,.\reshade-shaders\Shaders");
            IniFileService.WriteValue(reshadeIni, "GENERAL", "PresetPath", @".\ReShadePreset.ini");

            var enabledTechs = new List<string>();
            if (v.EnableClearClarity) enabledTechs.Add("WuWa_ClearClarity@WuWa_ClearClarity.fx");
            if (v.EnableClearSharpen) enabledTechs.Add("WuWa_ClearSharpen@WuWa_ClearSharpen.fx");

            string presetPath = Path.Combine(env.Win64Folder, "ReShadePreset.ini");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var presetLines = new List<string>
            {
                $"Techniques={string.Join(",", enabledTechs)}",
                $"TechniqueSorting=WuWa_ClearClarity@WuWa_ClearClarity.fx,WuWa_ClearSharpen@WuWa_ClearSharpen.fx",
                "",
                "[WuWa_ClearSharpen.fx]",
                $"Sharpness={v.SharpenStrength.ToString("F3", inv)}",
                "ClampLimit=0.060",
                "",
                "[WuWa_ClearClarity.fx]",
                $"ClarityStrength={v.ClarityStrength.ToString("F3", inv)}",
                $"VibranceBoost={v.VibranceBoost.ToString("F3", inv)}",
                "BlackFloor=0.006"
            };
            File.WriteAllLines(presetPath, presetLines, new System.Text.UTF8Encoding(false));

            // 3. 安全同步 Engine.ini（首次修改自动备份）
            if (File.Exists(env.EngineIniPath))
            {
                Directory.CreateDirectory(GameDiscoveryService.StudioDataDirectory);
                if (!File.Exists(EngineBackupPath))
                    File.Copy(env.EngineIniPath, EngineBackupPath, overwrite: false);

                const string sec = "/Script/Engine.RendererSettings";
                if (v.DisableMotionBlur)
                    IniFileService.WriteValue(env.EngineIniPath, sec, "r.DefaultFeature.MotionBlur", "0");
                else
                    IniFileService.RemoveKey(env.EngineIniPath, sec, "r.DefaultFeature.MotionBlur");

                if (v.DisableChromaticAberration)
                    IniFileService.WriteValue(env.EngineIniPath, sec, "r.SceneColorFringeQuality", "0");
                else
                    IniFileService.RemoveKey(env.EngineIniPath, sec, "r.SceneColorFringeQuality");

                if (v.ForceAniso16x)
                    IniFileService.WriteValue(env.EngineIniPath, sec, "r.MaxAnisotropy", "16");
            }

            return (true, "已应用 ReShade 中文化、轻量画质滤镜预设与 Engine.ini 清晰度配置！");
        }
        catch (Exception ex)
        {
            return (false, $"保存画质配置失败：{ex.Message}");
        }
    }

    public (bool Ok, string Message) RestoreEngineIniBackup(GameEnvironmentInfo env)
    {
        if (!env.IsValid) return (false, "游戏路径无效。");
        if (!File.Exists(EngineBackupPath)) return (false, "未找到 Engine.ini 备份文件（尚未修改过 Engine.ini）。");
        try
        {
            File.Copy(EngineBackupPath, env.EngineIniPath, overwrite: true);
            return (true, "已无损还原原始 Engine.ini 文件！");
        }
        catch (Exception ex)
        {
            return (false, $"还原失败：{ex.Message}");
        }
    }

    public static bool FilesEqualSha256(string pathA, string pathB)
    {
        try
        {
            var fiA = new FileInfo(pathA);
            var fiB = new FileInfo(pathB);
            if (fiA.Length != fiB.Length) return false;
            using var sha = SHA256.Create();
            using var sA = File.OpenRead(pathA);
            using var sB = File.OpenRead(pathB);
            return sha.ComputeHash(sA).SequenceEqual(sha.ComputeHash(sB));
        }
        catch
        {
            return false;
        }
    }
}
