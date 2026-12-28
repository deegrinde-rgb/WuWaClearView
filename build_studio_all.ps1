# SPDX-License-Identifier: GPL-3.0-only
# 一键构建 WuWaClearView C++20 插件 + WuWaClearView Studio 桌面端一体化软件包
# 可选参数：-ReShadeDxgiPath <path\to\dxgi.dll>  自动将官方 ReShade (Full Add-on Support) 核心打包进 runtime/

param(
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
$runtimeDir = Join-Path $studioDist 'runtime'
$runtimeShadersDir = Join-Path $runtimeDir 'shaders'
$localVendorDir = Join-Path $root '_vendor_reshade'

Write-Host '=== [1/3] 构建 C++20 插件与运行全部 CTest 单元测试 ===' -ForegroundColor Cyan
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build_windows.ps1')
if ($LASTEXITCODE -ne 0) { throw 'C++ 插件编译或单元测试失败。' }

Write-Host ''
Write-Host '=== [2/3] 构建 WuWaClearView Studio (.NET 6 WPF) ===' -ForegroundColor Cyan
if (Test-Path $studioDist) { Remove-Item -Recurse -Force -LiteralPath $studioDist }
New-Item -ItemType Directory -Force -Path $studioDist, $runtimeDir, $runtimeShadersDir | Out-Null

& dotnet publish $studioProj -c Release -r win-x64 --no-self-contained -o $studioDist
if ($LASTEXITCODE -ne 0) { throw 'WuWaClearView Studio 编译发布失败。' }

Write-Host ''
Write-Host '=== [3/3] 整合插件、DXC 运行时与自研滤镜至内置 runtime/ ===' -ForegroundColor Cyan
Get-ChildItem -LiteralPath $addonDist -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $runtimeDir $_.Name) -Force
}

Get-ChildItem -LiteralPath (Join-Path $root 'shaders') -Filter '*.fx' -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $runtimeShadersDir $_.Name) -Force
}

# 可选整合本机已准备好的 ReShade (Full Add-on Support) 核心 dxgi.dll（不随 Git 源码分发）
$dxgiCandidates = @()
if ($ReShadeDxgiPath) { $dxgiCandidates += $ReShadeDxgiPath }
$dxgiCandidates += @(
    (Join-Path $localVendorDir 'dxgi.dll'),
    (Join-Path $env:LOCALAPPDATA 'WuWaClearViewStudio\vendor\dxgi.dll')
)
$dxgiSrc = $dxgiCandidates | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
if ($dxgiSrc) {
    Copy-Item -LiteralPath $dxgiSrc -Destination (Join-Path $runtimeDir 'dxgi.dll') -Force
    Write-Host "已整合 ReShade 核心: $dxgiSrc" -ForegroundColor Green
} else {
    Write-Host '提示：未指定本地 ReShade dxgi.dll（开源源码仓不内置第三方 ReShade 二进制）。' -ForegroundColor Yellow
    Write-Host '      如需打入一体包，请从 https://reshade.me/ 下载 with full add-on support 版本并将 dxgi.dll 放入 _vendor_reshade\dxgi.dll 或通过 -ReShadeDxgiPath 指定。' -ForegroundColor Yellow
}

$iniCandidates = @()
if ($ReShadeIniPath) { $iniCandidates += $ReShadeIniPath }
$iniCandidates += @(
    (Join-Path $localVendorDir 'ReShade.ini'),
    (Join-Path $env:LOCALAPPDATA 'WuWaClearViewStudio\vendor\ReShade.ini')
)
$iniSrc = $iniCandidates | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
if ($iniSrc) {
    Copy-Item -LiteralPath $iniSrc -Destination (Join-Path $runtimeDir 'ReShade.ini') -Force
}

Write-Host ''
Write-Host "ALL-IN-ONE STUDIO BUILD SUCCEEDED: $studioDist" -ForegroundColor Green
Get-ChildItem -LiteralPath $runtimeDir -Recurse -File | Select-Object @{Name='RuntimeAsset';Expression={$_.FullName.Substring($runtimeDir.Length+1)}}, Length | Format-Table -AutoSize
