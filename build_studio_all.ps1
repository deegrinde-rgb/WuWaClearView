# SPDX-License-Identifier: GPL-3.0-only
# 一键构建鸣潮视角反虚化插件 (C++20 Addon + 零门槛单文件自包含安装器 EXE)

param(
    [switch]$FrameworkDependent,
    [string]$ReShadeDxgiPath = '',
    [string]$ReShadeIniPath = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding = [Console]::OutputEncoding

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$addonDist = Join-Path $root 'dist\WuWaClearView'
$studioProj = Join-Path $root 'studio\WuWaClearViewStudio.csproj'
$studioDist = Join-Path $root 'dist\WuWaClearViewStudio'
$payloadStage = Join-Path $root 'build\embedded_payload'
$singleFileDist = Join-Path $root 'dist\SingleFile'
$runtimeDir = Join-Path $studioDist 'runtime'
$runtimeShadersDir = Join-Path $runtimeDir 'shaders'
$localVendorDir = Join-Path $root '_vendor_reshade'

Write-Host '=== [1/3] 构建 C++20 插件与运行全部 19 项 CTest 单元测试 ===' -ForegroundColor Cyan
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build_windows.ps1')
if ($LASTEXITCODE -ne 0) { throw 'C++ 插件编译或单元测试失败。' }

Write-Host ''
Write-Host '=== [2/3] 整理内嵌插件载荷（插件 + DXC + 滤镜 + 开源协议） ===' -ForegroundColor Cyan
if (Test-Path $payloadStage) { Remove-Item -Recurse -Force -LiteralPath $payloadStage }
New-Item -ItemType Directory -Force -Path $payloadStage, (Join-Path $payloadStage 'shaders') | Out-Null

Get-ChildItem -LiteralPath $addonDist -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $payloadStage $_.Name) -Force
}
Get-ChildItem -LiteralPath (Join-Path $root 'shaders') -Filter '*.fx' -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $payloadStage (Join-Path 'shaders' $_.Name)) -Force
}

Write-Host ''
if ($FrameworkDependent) {
    Write-Host '=== [3/3] 构建轻量目录版管理工具 (.NET 6 WPF) ===' -ForegroundColor Cyan
    if (Test-Path $studioDist) { Remove-Item -Recurse -Force -LiteralPath $studioDist }
    New-Item -ItemType Directory -Force -Path $studioDist, $runtimeDir, $runtimeShadersDir | Out-Null
    & dotnet publish $studioProj -c Release -r win-x64 --no-self-contained -o $studioDist
    if ($LASTEXITCODE -ne 0) { throw '桌面工具编译发布失败。' }
    Copy-Item -Path (Join-Path $payloadStage '*') -Destination $runtimeDir -Recurse -Force
} else {
    Write-Host '=== [3/3] 构建零门槛单文件自包含安装器 EXE (含 .NET 运行时与全部插件载荷) ===' -ForegroundColor Cyan
    if (Test-Path $singleFileDist) { Remove-Item -Recurse -Force -LiteralPath $singleFileDist }
    New-Item -ItemType Directory -Force -Path $singleFileDist | Out-Null

    & dotnet publish $studioProj -c Release -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        "-p:EmbeddedPayloadDir=$payloadStage" `
        -o $singleFileDist
    if ($LASTEXITCODE -ne 0) { throw '单文件自包含安装器构建失败。' }

    # 同步生成易识别的发行单文件副本：dist\WuWaClearView-Setup.exe
    $builtExe = Join-Path $singleFileDist 'WuWaClearView.exe'
    $setupExe = Join-Path $root 'dist\WuWaClearView-Setup.exe'
    Copy-Item -LiteralPath $builtExe -Destination $setupExe -Force

    # 可选将本机已缓存的 ReShade 核心放入 %LOCALAPPDATA%\WuWaClearViewStudio\vendor（仅加速本机首次运行）
    $dxgiCandidates = @()
    if ($ReShadeDxgiPath) { $dxgiCandidates += $ReShadeDxgiPath }
    $dxgiCandidates += @(
        (Join-Path $localVendorDir 'dxgi.dll'),
        (Join-Path $env:LOCALAPPDATA 'WuWaClearViewStudio\vendor\dxgi.dll')
    )
    $dxgiSrc = $dxgiCandidates | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
    if ($dxgiSrc) {
        $vendorCache = Join-Path $env:LOCALAPPDATA 'WuWaClearViewStudio\vendor'
        New-Item -ItemType Directory -Force -Path $vendorCache | Out-Null
        $dstCache = Join-Path $vendorCache 'dxgi.dll'
        if (-not [string]::Equals($dxgiSrc, $dstCache, [System.StringComparison]::OrdinalIgnoreCase)) {
            Copy-Item -LiteralPath $dxgiSrc -Destination $dstCache -Force
        }
    }

    $sizeMb = [Math]::Round((Get-Item $setupExe).Length / 1MB, 1)
    Write-Host ''
    Write-Host "SINGLE-FILE INSTALLER BUILD SUCCEEDED: $setupExe ($sizeMb MB)" -ForegroundColor Green
}
