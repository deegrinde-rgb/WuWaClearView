using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using WuWaClearViewStudio.Services;

namespace WuWaClearViewStudio;

public partial class MainWindow : Window
{
    private readonly RuntimeBundleService _bundle = new();
    private readonly BuildRunnerService _builder = new();

    private GameEnvironmentInfo _env = new();
    private ClearViewConfigModel _cfg = new();
    private VisualSettingsModel _visuals = new();
    private string? _recordingKeyTag;
    private bool _suppressSliderEvents;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => InitializeStudio();
    }

    private void InitializeStudio()
    {
        string detected = GameDiscoveryService.AutoDetectGameRoot();
        GamePathBox.Text = detected;
        SourceRootBox.Text = BuildRunnerService.LocateProjectRoot();
        RefreshAllState();
    }

    private void RefreshAllState()
    {
        _env = GameDiscoveryService.TryResolve(GamePathBox.Text.Trim());
        if (_env.IsValid) GameDiscoveryService.SaveGameRootOnly(_env.RootFolder);

        _cfg = _bundle.LoadClearViewConfig(_env);
        _visuals = _bundle.LoadVisualSettings(_env);
        var deploy = _bundle.InspectDeployment(_env);

        // 更新侧边状态与总览信息
        if (!_env.IsValid)
        {
            SideStatusDot.Fill = (Brush)FindResource("DangerRedBrush");
            SideStatusText.Text = "未找到游戏目录";
            SideVersionText.Text = "请在右侧指定鸣潮路径";
            GameMetaText.Text = "未检测到 Client-Win64-Shipping.exe，请点击「浏览定位」选择鸣潮目录。";
            Dx12BadgeText.Text = "未知模式";
            FixDx12Btn.Visibility = Visibility.Collapsed;
        }
        else
        {
            GameMetaText.Text = $"客户端版本：{_env.DetectedVersion}  |  编译时间：{_env.ClientTimestamp}  |  运行状态：{(_env.IsGameRunning ? "运行中（部署前请先退出）" : "未运行")}";
            SideVersionText.Text = $"鸣潮 {_env.DetectedVersion} · {(_env.IsDx12Mode ? "DX12" : "DX11")}";

            if (_env.IsDx12Mode)
            {
                Dx12Badge.Background = new SolidColorBrush(Color.FromRgb(0x10, 0x2C, 0x28));
                Dx12Badge.BorderBrush = new SolidColorBrush(Color.FromRgb(0x05, 0x96, 0x69));
                Dx12BadgeText.Foreground = (Brush)FindResource("SuccessGreenBrush");
                Dx12BadgeText.Text = "DX12 模式正常";
                FixDx12Btn.Visibility = Visibility.Collapsed;
            }
            else
            {
                Dx12Badge.Background = new SolidColorBrush(Color.FromRgb(0x35, 0x16, 0x1E));
                Dx12Badge.BorderBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
                Dx12BadgeText.Foreground = (Brush)FindResource("DangerRedBrush");
                Dx12BadgeText.Text = "警告：当前为 DX11 模式";
                FixDx12Btn.Visibility = Visibility.Visible;
            }

            if (deploy.IsPausedInVault)
            {
                SideStatusDot.Fill = (Brush)FindResource("WarnAmberBrush");
                SideStatusText.Text = "已暂停（纯净原版）";
                PauseResumeBtn.Content = "从隔离舱恢复增强模式";
            }
            else if (deploy.AllSynced)
            {
                SideStatusDot.Fill = (Brush)FindResource("SuccessGreenBrush");
                SideStatusText.Text = "已就绪（全部同步）";
                PauseResumeBtn.Content = "暂停切回纯净原版";
            }
            else if (deploy.IsDeployed)
            {
                SideStatusDot.Fill = (Brush)FindResource("AccentCyanBrush");
                SideStatusText.Text = "有新版本可同步";
                PauseResumeBtn.Content = "暂停切回纯净原版";
            }
            else
            {
                SideStatusDot.Fill = (Brush)FindResource("WarnAmberBrush");
                SideStatusText.Text = "尚未部署";
                PauseResumeBtn.Content = "暂停切回纯净原版";
            }

            if (_env.VersionChangedSinceLastRun)
            {
                VersionAlertBanner.Visibility = Visibility.Visible;
                VersionAlertText.Text = $"检测到《鸣潮》客户端发生更新（上次记录：{_env.PreviousRecordedVersion} -> 当前：{_env.DetectedVersion} / {_env.ClientTimestamp}）。建议先核对缓存或在游戏内观察「实时健康诊断」是否正常命中。";
            }
            else
            {
                VersionAlertBanner.Visibility = Visibility.Collapsed;
            }
        }

        ComponentsList.ItemsSource = deploy.Components;

        // 填充反虚化页控件
        RadioModeOff.IsChecked = _cfg.AntiFadeMode == 0;
        RadioModeSolid.IsChecked = _cfg.AntiFadeMode == 1;
        RadioModeSoft.IsChecked = _cfg.AntiFadeMode == 2;
        ChkAutoMenuSuspend.IsChecked = _cfg.AutoMenuSuspend;
        ChkEnableSoftMode.IsChecked = _cfg.EnableSoftMode;
        ChkPreserveZeroHide.IsChecked = _cfg.PreserveZeroHide;
        ChkHideUid.IsChecked = _cfg.HideUID;
        ChkHideUnderwater.IsChecked = _cfg.HideUnderwaterDistortion;
        ChkEnableDiskCache.IsChecked = _cfg.EnableDiskCache;
        ChkEnableHotkeys.IsChecked = _cfg.EnableHotkeys;
        ChkShowToast.IsChecked = _cfg.ShowToast;

        KeyPhotoBtn.Content = FormatVkName(_cfg.PhotoModeVK);
        KeyFadeBtn.Content = FormatVkName(_cfg.CycleAntiFadeVK);
        KeyUidBtn.Content = FormatVkName(_cfg.ToggleUidVK);
        KeyWaterBtn.Content = FormatVkName(_cfg.ToggleUnderwaterVK);

        // 填充画质页控件
        _suppressSliderEvents = true;
        ChkReShadeChinese.IsChecked = _visuals.ReShadeChineseMode;
        ChkShowFps.IsChecked = _visuals.ShowFpsCounter;
        KeyReShadeBtn.Content = FormatVkName(_visuals.ReShadeOverlayKey);
        ChkClearSharpen.IsChecked = _visuals.EnableClearSharpen;
        SliderSharpen.Value = _visuals.SharpenStrength;
        ValSharpenText.Text = _visuals.SharpenStrength.ToString("F2");
        ChkClearClarity.IsChecked = _visuals.EnableClearClarity;
        SliderClarity.Value = _visuals.ClarityStrength;
        ValClarityText.Text = _visuals.ClarityStrength.ToString("F2");
        SliderVibrance.Value = _visuals.VibranceBoost;
        ValVibranceText.Text = _visuals.VibranceBoost.ToString("F2");
        ChkNoMotionBlur.IsChecked = _visuals.DisableMotionBlur;
        ChkNoChromatic.IsChecked = _visuals.DisableChromaticAberration;
        ChkAniso16x.IsChecked = _visuals.ForceAniso16x;
        _suppressSliderEvents = false;

        RefreshCacheAndDiagnostics();
    }

    private void RefreshCacheAndDiagnostics()
    {
        var cache = CacheAndDiagService.ScanDiskCache(_cfg.CacheDirectory);
        StatTotalCache.Text = cache.TotalFiles.ToString();
        StatPatchedCache.Text = cache.PatchedFiles.ToString();
        StatNoMatchCache.Text = cache.NoMatchFiles.ToString();
        StatCacheSize.Text = $"{cache.TotalSizeMb:F1} MB";
        CacheDirPathText.Text = $"缓存目录：{cache.CacheDir}";

        if (cache.TotalFiles > 0)
        {
            double patchedPct = cache.PatchedFiles * 100.0 / cache.TotalFiles;
            double noMatchPct = Math.Max(0.0, 100.0 - patchedPct);
            ColBarPatched.Width = new GridLength(Math.Max(cache.PatchedFiles, 0.001), GridUnitType.Star);
            ColBarNoMatch.Width = new GridLength(Math.Max(cache.NoMatchFiles, 0.001), GridUnitType.Star);
            StatCacheRatioText.Text = $"补丁命中 {patchedPct:F1}% · 快速跳过 {noMatchPct:F1}%";
        }
        else
        {
            ColBarPatched.Width = new GridLength(1, GridUnitType.Star);
            ColBarNoMatch.Width = new GridLength(1, GridUnitType.Star);
            StatCacheRatioText.Text = "等待首次启动游戏后自动采集着色器缓存";
        }

        var diag = CacheAndDiagService.ReadDiagnostics(_env, _cfg.CacheDirectory);
        string rsStatus = diag.ReShadeLoadedOk ? "ReShade 加载正常" : "尚未检测到 ReShade 日志";
        string addonStatus = diag.AddonLoadedOk ? "WuWaClearView 插件加载正常" : "尚未检测到插件运行记录";
        DiagHealthSummary.Foreground = (diag.ReShadeLoadedOk && diag.AddonLoadedOk)
            ? (Brush)FindResource("SuccessGreenBrush")
            : (Brush)FindResource("WarnAmberBrush");
        DiagHealthSummary.Text = $"{rsStatus}  |  {addonStatus}  |  显卡：{diag.GpuInfoLine}" +
                                 (string.IsNullOrEmpty(diag.LastLogTime) ? "" : $"  |  上次日志：{diag.LastLogTime}");
        DiagReportBox.Text = diag.RawDiagnosticReport;
    }

    private ClearViewConfigModel CollectAntiFadeConfigFromUi()
    {
        _cfg.AntiFadeMode = RadioModeOff.IsChecked == true ? 0 : (RadioModeSoft.IsChecked == true ? 2 : 1);
        _cfg.AutoMenuSuspend = ChkAutoMenuSuspend.IsChecked == true;
        _cfg.EnableSoftMode = ChkEnableSoftMode.IsChecked == true;
        _cfg.PreserveZeroHide = ChkPreserveZeroHide.IsChecked == true;
        _cfg.HideUID = ChkHideUid.IsChecked == true;
        _cfg.HideUnderwaterDistortion = ChkHideUnderwater.IsChecked == true;
        _cfg.EnableDiskCache = ChkEnableDiskCache.IsChecked == true;
        _cfg.EnableHotkeys = ChkEnableHotkeys.IsChecked == true;
        _cfg.ShowToast = ChkShowToast.IsChecked == true;
        _cfg.ChineseUI = ChkReShadeChinese.IsChecked == true;
        return _cfg;
    }

    private VisualSettingsModel CollectVisualsFromUi()
    {
        _visuals.ReShadeChineseMode = ChkReShadeChinese.IsChecked == true;
        _visuals.ShowFpsCounter = ChkShowFps.IsChecked == true;
        _visuals.EnableClearSharpen = ChkClearSharpen.IsChecked == true;
        _visuals.SharpenStrength = Math.Round(SliderSharpen.Value, 2);
        _visuals.EnableClearClarity = ChkClearClarity.IsChecked == true;
        _visuals.ClarityStrength = Math.Round(SliderClarity.Value, 2);
        _visuals.VibranceBoost = Math.Round(SliderVibrance.Value, 2);
        _visuals.DisableMotionBlur = ChkNoMotionBlur.IsChecked == true;
        _visuals.DisableChromaticAberration = ChkNoChromatic.IsChecked == true;
        _visuals.ForceAniso16x = ChkAniso16x.IsChecked == true;
        return _visuals;
    }

    private void SetStatus(string msg, bool isError = false)
    {
        StatusBarText.Text = $"[{DateTime.Now:HH:mm:ss}] {msg}";
        StatusBarText.Foreground = isError
            ? (Brush)FindResource("DangerRedBrush")
            : (Brush)FindResource("AccentCyanBrush");
    }

    // ==================== 窗口与导航 ====================

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void MinimizeBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageOverview == null) return;
        PageOverview.Visibility = NavOverview.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageAntiFade.Visibility = NavAntiFade.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageVisuals.Visibility = NavVisuals.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageCacheDiag.Visibility = NavCacheDiag.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageBuild.Visibility = NavBuild.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (NavCacheDiag.IsChecked == true) RefreshCacheAndDiagnostics();
    }

    // ==================== 总览页事件 ====================

    private void BrowseGameBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择《鸣潮》目录中的 launcher.exe 或 Client-Win64-Shipping.exe",
            Filter = "鸣潮可执行文件|launcher.exe;Wuthering Waves.exe;Client-Win64-Shipping.exe|所有文件|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog(this) == true)
        {
            GamePathBox.Text = Path.GetDirectoryName(dlg.FileName) ?? "";
            RefreshAllState();
            SetStatus(_env.IsValid ? $"已识别游戏目录：{_env.RootFolder}" : "所选路径不是有效的鸣潮目录", !_env.IsValid);
        }
    }

    private void RefreshAllBtn_Click(object sender, RoutedEventArgs e)
    {
        RefreshAllState();
        SetStatus("已刷新游戏目录、组件哈希与缓存状态。");
    }

    private void FixDx12Btn_Click(object sender, RoutedEventArgs e)
    {
        if (GameDiscoveryService.ForceEnableDx12(_env))
        {
            RefreshAllState();
            SetStatus("已将启动器配置恢复为 DirectX 12 模式！");
        }
        else
        {
            SetStatus("未能自动修改 RHI_setting.json，请在官方启动器中取消勾选「使用 DX11 启动」。", true);
        }
    }

    private void AckVersionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_env.IsValid)
        {
            GameDiscoveryService.SaveKnownGoodVersion(_env);
            VersionAlertBanner.Visibility = Visibility.Collapsed;
            SetStatus($"已记录当前客户端版本 {_env.DetectedVersion} 为已确认基线。");
        }
    }

    private async void DeployBtn_Click(object sender, RoutedEventArgs e)
    {
        _env = GameDiscoveryService.TryResolve(GamePathBox.Text.Trim());
        if (!_env.IsValid)
        {
            const string msg = "请先选择有效的《鸣潮》安装目录（可点击「浏览」选择游戏文件夹或 launcher.exe）。";
            SetStatus(msg, true);
            MessageBox.Show(this, msg, "目录未选择", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DeployBtn.IsEnabled = false;
        PauseResumeBtn.IsEnabled = false;
        UninstallBtn.IsEnabled = false;
        ImportReShadeBtn.IsEnabled = false;
        InstallProgressPanel.Visibility = Visibility.Visible;
        InstallProgressBar.Value = 4;
        InstallProgressPct.Text = "4%";
        InstallProgressText.Text = "正在初始化安装环境...";

        var progress = new Progress<(int Percent, string Status)>(p =>
        {
            InstallProgressBar.Value = Math.Clamp(p.Percent, 0, 100);
            InstallProgressPct.Text = $"{Math.Clamp(p.Percent, 0, 100)}%";
            InstallProgressText.Text = p.Status;
            SetStatus(p.Status);
        });

        var cfg = CollectAntiFadeConfigFromUi();
        var visuals = CollectVisualsFromUi();
        var (ok, resultMsg) = await _bundle.DeployAllAsync(_env, cfg, visuals, progress);

        InstallProgressPanel.Visibility = Visibility.Collapsed;
        DeployBtn.IsEnabled = true;
        PauseResumeBtn.IsEnabled = true;
        UninstallBtn.IsEnabled = true;
        ImportReShadeBtn.IsEnabled = true;

        RefreshAllState();
        SetStatus(resultMsg, !ok);

        if (ok)
        {
            MessageBox.Show(
                this,
                "鸣潮视角反虚化插件已安装并生效！\n\n" +
                "• 直接通过官方启动器进入游戏即可享受 DX12 满帧反虚化。\n" +
                "• 游戏内快捷键：F8 一键拍照鉴赏  |  F9 切换实心/柔和/关闭  |  F10 隐藏 UID  |  Home 打开中文面板。",
                "安装成功",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(this, resultMsg, "安装提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ImportReShadeBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择官方 ReShade_Setup_*_Addon.exe 或已提取的 dxgi.dll",
            Filter = "ReShade 官方安装包或核心|ReShade_Setup*Addon*.exe;dxgi.dll;ReShade64.dll|所有文件|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog(this) == true)
        {
            var (ok, msg) = _bundle.ImportLocalReShadeFile(dlg.FileName);
            RefreshAllState();
            SetStatus(msg, !ok);
            if (!ok) MessageBox.Show(this, msg, "导入提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void PauseResumeBtn_Click(object sender, RoutedEventArgs e)
    {
        _env = GameDiscoveryService.TryResolve(GamePathBox.Text.Trim());
        var deploy = _bundle.InspectDeployment(_env);
        var (ok, msg) = deploy.IsPausedInVault
            ? _bundle.ResumeFromVault(_env)
            : _bundle.PauseToCleanVanilla(_env);
        RefreshAllState();
        SetStatus(msg, !ok);
    }

    private void LaunchGameBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_env.IsValid || !File.Exists(_env.LauncherExePath))
        {
            SetStatus("未找到《鸣潮》启动器可执行文件。", true);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _env.LauncherExePath,
                WorkingDirectory = Path.GetDirectoryName(_env.LauncherExePath),
                UseShellExecute = true
            });
            SetStatus($"已启动：{_env.LauncherExePath}");
        }
        catch (Exception ex)
        {
            SetStatus($"启动失败：{ex.Message}", true);
        }
    }

    private void UninstallBtn_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "确定要从《鸣潮》Win64 目录彻底清理 ReShade、WuWaClearView 插件与滤镜文件吗？（不会动游戏本体和本地磁盘缓存）",
                "确认纯净卸载", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _env = GameDiscoveryService.TryResolve(GamePathBox.Text.Trim());
        var (ok, msg) = _bundle.CleanUninstall(_env);
        RefreshAllState();
        SetStatus(msg, !ok);
    }

    // ==================== 反虚化与快捷键页事件 ====================

    private void PresetDaily_Click(object sender, RoutedEventArgs e)
    {
        RadioModeSolid.IsChecked = true;
        ChkAutoMenuSuspend.IsChecked = true;
        ChkEnableSoftMode.IsChecked = true;
        ChkPreserveZeroHide.IsChecked = false;
        ChkHideUid.IsChecked = false;
        ChkHideUnderwater.IsChecked = false;
        ChkEnableDiskCache.IsChecked = true;
        SaveAntiFadeConfigBtn_Click(sender, e);
        SetStatus("已应用「日常探索平衡」预设并同步配置！");
    }

    private void PresetPhoto_Click(object sender, RoutedEventArgs e)
    {
        RadioModeSolid.IsChecked = true;
        ChkAutoMenuSuspend.IsChecked = true;
        ChkEnableSoftMode.IsChecked = true;
        ChkPreserveZeroHide.IsChecked = false;
        ChkHideUid.IsChecked = true;
        ChkHideUnderwater.IsChecked = true;
        ChkEnableDiskCache.IsChecked = true;
        SaveAntiFadeConfigBtn_Click(sender, e);
        SetStatus("已应用「极致摄影鉴赏」预设并同步配置！");
    }

    private void PresetSoft_Click(object sender, RoutedEventArgs e)
    {
        RadioModeSoft.IsChecked = true;
        ChkAutoMenuSuspend.IsChecked = true;
        ChkEnableSoftMode.IsChecked = true;
        ChkPreserveZeroHide.IsChecked = true;
        ChkEnableDiskCache.IsChecked = true;
        SaveAntiFadeConfigBtn_Click(sender, e);
        SetStatus("已应用「防穿模柔和观摩」预设（重启游戏后零值隐藏保护将自动生效）！");
    }

    private void RecordKeyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
        {
            _recordingKeyTag = tag;
            btn.Content = "请按键...";
            SetStatus("正在录制快捷键：请直接按下任意键盘按键（按 Backspace/Delete 禁用，按 Esc 取消）");
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_recordingKeyTag == null) return;
        e.Handled = true;
        Key k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k == Key.Escape)
        {
            _recordingKeyTag = null;
            RefreshAllState();
            SetStatus("已取消按键录制。");
            return;
        }

        int vk = (k == Key.Back || k == Key.Delete) ? 0 : KeyInterop.VirtualKeyFromKey(k);
        switch (_recordingKeyTag)
        {
            case "Photo":
                _cfg.PhotoModeVK = vk;
                KeyPhotoBtn.Content = FormatVkName(vk);
                break;
            case "Fade":
                _cfg.CycleAntiFadeVK = vk;
                KeyFadeBtn.Content = FormatVkName(vk);
                break;
            case "Uid":
                _cfg.ToggleUidVK = vk;
                KeyUidBtn.Content = FormatVkName(vk);
                break;
            case "Water":
                _cfg.ToggleUnderwaterVK = vk;
                KeyWaterBtn.Content = FormatVkName(vk);
                break;
            case "ReShade":
                _visuals.ReShadeOverlayKey = vk > 0 ? vk : 36;
                KeyReShadeBtn.Content = FormatVkName(_visuals.ReShadeOverlayKey);
                break;
        }
        _recordingKeyTag = null;
        SetStatus($"已录制快捷键：{FormatVkName(vk)}（别忘了点击下方保存按钮同步到配置）");
    }

    private void SaveAntiFadeConfigBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_env.IsValid) { SetStatus("请先在总览页配置有效的鸣潮目录。", true); return; }
        _bundle.SaveClearViewConfig(_env, CollectAntiFadeConfigFromUi());
        SetStatus("已保存并同步配置到 WuWaClearView.ini！");
    }

    // ==================== 画质与 ReShade 中文化事件 ====================

    private void VisualSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSliderEvents || ValSharpenText == null) return;
        ValSharpenText.Text = SliderSharpen.Value.ToString("F2");
        ValClarityText.Text = SliderClarity.Value.ToString("F2");
        ValVibranceText.Text = SliderVibrance.Value.ToString("F2");
    }

    private void SaveVisualsBtn_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = _bundle.ApplyVisualAndReShadeSettings(_env, CollectVisualsFromUi());
        SetStatus(msg, !ok);
    }

    private void RestoreEngineBtn_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = _bundle.RestoreEngineIniBackup(_env);
        if (ok) RefreshAllState();
        SetStatus(msg, !ok);
    }

    // ==================== 缓存与诊断事件 ====================

    private void RefreshDiagBtn_Click(object sender, RoutedEventArgs e)
    {
        RefreshCacheAndDiagnostics();
        SetStatus("已刷新缓存统计与运行诊断报告。");
    }

    private void OpenCacheDirBtn_Click(object sender, RoutedEventArgs e)
    {
        string dir = CacheAndDiagService.ResolveCacheDirectory(_cfg.CacheDirectory);
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
    }

    private void ClearCacheBtn_Click(object sender, RoutedEventArgs e)
    {
        int n = CacheAndDiagService.ClearDiskCache(_cfg.CacheDirectory);
        RefreshCacheAndDiagnostics();
        SetStatus($"已清理 {n} 个本地 DXIL 磁盘缓存文件。");
    }

    private void CopyDiagBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(DiagHealthSummary.Text + Environment.NewLine + Environment.NewLine + DiagReportBox.Text);
            SetStatus("已将诊断摘要复制到剪贴板！");
        }
        catch (Exception ex)
        {
            SetStatus($"复制失败：{ex.Message}", true);
        }
    }

    private void OpenWin64Btn_Click(object sender, RoutedEventArgs e)
    {
        if (_env.IsValid && Directory.Exists(_env.Win64Folder))
            Process.Start(new ProcessStartInfo { FileName = _env.Win64Folder, UseShellExecute = true });
    }

    // ==================== 本地编译工坊事件 ====================

    private async void RunBuildBtn_Click(object sender, RoutedEventArgs e)
    {
        string root = SourceRootBox.Text.Trim();
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
        {
            SetStatus("源码根目录无效。", true);
            return;
        }
        RunBuildBtn.IsEnabled = false;
        BuildLogBox.Clear();
        SetStatus("正在编译 C++20 插件并运行全部 19 项单元测试，请稍候...");

        var (ok, summary) = await _builder.RunBuildAndSyncAsync(root, _bundle, line =>
        {
            Dispatcher.Invoke(() =>
            {
                BuildLogBox.AppendText(line + Environment.NewLine);
                BuildLogBox.ScrollToEnd();
            });
        });

        RunBuildBtn.IsEnabled = true;
        RefreshAllState();
        SetStatus(summary, !ok);
    }

    private void OpenSourceDirBtn_Click(object sender, RoutedEventArgs e)
    {
        string root = SourceRootBox.Text.Trim();
        if (Directory.Exists(root))
            Process.Start(new ProcessStartInfo { FileName = root, UseShellExecute = true });
    }

    private static string FormatVkName(int vk)
    {
        if (vk <= 0) return "已禁用";
        if (vk >= 0x70 && vk <= 0x87) return $"F{vk - 0x70 + 1}";
        if ((vk >= '0' && vk <= '9') || (vk >= 'A' && vk <= 'Z')) return ((char)vk).ToString();
        return vk switch
        {
            0x24 => "Home",
            0x2D => "Insert",
            0x2E => "Delete",
            0x23 => "End",
            0x21 => "PageUp",
            0x22 => "PageDown",
            0xDC => "\\",
            _ => $"VK_0x{vk:X2}"
        };
    }
}
