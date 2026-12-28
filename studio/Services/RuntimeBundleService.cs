using System.IO;
using System.Security.Cryptography;

namespace WuWaClearViewStudio.Services;

public enum ComponentSyncStatus
{
    Missing,
    Outdated,
    Synced,
    BundleMissing
}

public sealed class ComponentCheckItem
{
    public string DisplayName { get; set; } = "";
    public string FileName { get; set; } = "";
    public ComponentSyncStatus Status { get; set; }
    public string StatusText => Status switch
    {
        ComponentSyncStatus.Synced => "已同步最新",
        ComponentSyncStatus.Outdated => "有新版本可同步",
        ComponentSyncStatus.Missing => "未部署",
        ComponentSyncStatus.BundleMissing => "软件内置包缺失",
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
    public string RuntimeBundleDir { get; }
    public string ShadersSourceDir { get; }
    public string PauseVaultDir { get; }
    public string EngineBackupPath { get; }

    private static readonly (string Display, string FileName)[] CoreBinaries =
    {
        ("ReShade Add-on 核心宿主", "dxgi.dll"),
        ("WuWaClearView DX12 插件", "WuWaClearView.addon64"),
        ("DXC 着色器编解码引擎", "WuWaClearView.dxcompiler.dll"),
    };

    private static readonly string[] OptionalDocs =
    {
        "LICENSE", "NOTICE", "LICENSE-LLVM.txt", "LICENSE-MIT.txt", "LICENSE-MS.txt"
    };

    public RuntimeBundleService()
    {
        string exeDir = AppContext.BaseDirectory;
        RuntimeBundleDir = Path.Combine(exeDir, "runtime");
        ShadersSourceDir = Path.Combine(RuntimeBundleDir, "shaders");
        PauseVaultDir = Path.Combine(GameDiscoveryService.StudioDataDirectory, "pause_vault");
        EngineBackupPath = Path.Combine(GameDiscoveryService.StudioDataDirectory, "Engine.ini.backup");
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
                item.Status = ComponentSyncStatus.BundleMissing;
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
