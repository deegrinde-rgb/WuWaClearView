using System.Diagnostics;
using System.IO;

namespace WuWaClearViewStudio.Services;

/// <summary>
/// 本地自研构建引擎：自动调用本机 Visual Studio 2022 Build Tools 编译 C++20 插件、
/// 运行全部 CTest 单元测试，并在全部通过后自动热同步内置 runtime/ 载荷包。
/// </summary>
public sealed class BuildRunnerService
{
    public static string LocateProjectRoot()
    {
        // 从当前可执行文件或工作目录向上查找 build_windows.ps1
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            var dir = new DirectoryInfo(start);
            for (int i = 0; i < 6 && dir != null; i++)
            {
                if (File.Exists(Path.Combine(dir.FullName, "build_windows.ps1")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        return "";
    }

    public async Task<(bool Ok, string Summary)> RunBuildAndSyncAsync(
        string projectRoot,
        RuntimeBundleService bundleService,
        Action<string> onLogLine,
        CancellationToken ct = default)
    {
        string script = Path.Combine(projectRoot, "build_windows.ps1");
        if (!File.Exists(script))
            return (false, "未找到 build_windows.ps1，请确认本机源码路径。");

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"",
            WorkingDirectory = projectRoot,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var proc = new Process { StartInfo = psi };
        proc.OutputDataReceived += (_, e) => { if (e.Data != null) onLogLine(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (e.Data != null) onLogLine("[ERR] " + e.Data); };

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        await proc.WaitForExitAsync(ct);

        if (proc.ExitCode != 0)
            return (false, $"构建或单元测试失败（退出码 {proc.ExitCode}），请查看下方日志。");

        // 将最新产物同步到 Studio 内置 runtime/ 目录
        string distDir = Path.Combine(projectRoot, "dist", "WuWaClearView");
        string shadersDir = Path.Combine(projectRoot, "shaders");
        try
        {
            Directory.CreateDirectory(bundleService.RuntimeBundleDir);
            Directory.CreateDirectory(bundleService.ShadersSourceDir);

            foreach (var f in new[] { "WuWaClearView.addon64", "WuWaClearView.dxcompiler.dll", "WuWaClearView.ini", "LICENSE", "NOTICE", "LICENSE-LLVM.txt", "LICENSE-MIT.txt", "LICENSE-MS.txt" })
            {
                string src = Path.Combine(distDir, f);
                if (File.Exists(src))
                    File.Copy(src, Path.Combine(bundleService.RuntimeBundleDir, f), overwrite: true);
            }
            if (Directory.Exists(shadersDir))
            {
                foreach (var fx in Directory.GetFiles(shadersDir, "*.fx"))
                    File.Copy(fx, Path.Combine(bundleService.ShadersSourceDir, Path.GetFileName(fx)), overwrite: true);
            }
            onLogLine("=== 已将最新编译产物热同步至 Studio 内置运行时包 ===");
            return (true, "编译 + 全部单元测试通过，最新插件已同步到软件内置载荷包！");
        }
        catch (Exception ex)
        {
            return (false, $"编译成功，但同步内置载荷包失败：{ex.Message}");
        }
    }
}
