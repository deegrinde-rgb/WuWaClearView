# SPDX-License-Identifier: GPL-3.0-only
# Copyright (C) 2026 WuWaClearView

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding = [Console]::OutputEncoding
$env:VSLANG = '1033'
$ProgressPreference = 'SilentlyContinue'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$deps = Join-Path $root '_deps'
$build = Join-Path $root 'build'
$dist = Join-Path $root 'dist\WuWaClearView'

function Fail([string]$Message) {
    Write-Host ''
    Write-Host "BUILD FAILED: $Message" -ForegroundColor Red
    exit 1
}

function Find-Cmake {
    $cmd = Get-Command cmake.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $vsInstall = (& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | Select-Object -First 1)
        if ($vsInstall) {
            $bundled = Join-Path $vsInstall 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
            if (Test-Path -LiteralPath $bundled) { return $bundled }
        }
    }
    Fail '未找到 cmake.exe，请先安装 Visual Studio 2022 Build Tools（勾选 Desktop development with C++ 与 C++ CMake tools）。'
}

function Download-And-Expand([string]$Url, [string]$ZipPath, [string]$Destination) {
    if (Test-Path $Destination) { return }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $ZipPath) | Out-Null
    Write-Host "Downloading $Url ..."
    Invoke-WebRequest -Uri $Url -OutFile $ZipPath -UseBasicParsing
    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    Expand-Archive -Path $ZipPath -DestinationPath $Destination -Force
}

Write-Host '=== WuWaClearView Windows Build ===' -ForegroundColor Cyan
$cmakeExe = Find-Cmake
$ctestExe = Join-Path (Split-Path -Parent $cmakeExe) 'ctest.exe'
Write-Host "CMake: $cmakeExe"

New-Item -ItemType Directory -Force -Path $deps | Out-Null
if (Test-Path $dist) { Remove-Item -Recurse -Force -LiteralPath $dist }
New-Item -ItemType Directory -Force -Path $dist | Out-Null

# 拉取与上游一致的固定版本编译依赖（ReShade API / DXC v1.9.2602.24 / Dear ImGui v1.92.5-docking）
$reshadeRev = 'aae2b7ecc18096ccddca2c073b50727541220292'
Download-And-Expand "https://github.com/crosire/reshade/archive/$reshadeRev.zip" (Join-Path $deps 'reshade.zip') (Join-Path $deps 'reshade-src')
Download-And-Expand 'https://github.com/microsoft/DirectXShaderCompiler/archive/refs/tags/v1.9.2602.24.zip' (Join-Path $deps 'dxc-source.zip') (Join-Path $deps 'dxc-src')
Download-And-Expand 'https://github.com/microsoft/DirectXShaderCompiler/releases/download/v1.9.2602.24/dxc_2026_05_27.zip' (Join-Path $deps 'dxc-binary.zip') (Join-Path $deps 'dxc-bin')
Download-And-Expand 'https://github.com/ocornut/imgui/archive/refs/tags/v1.92.5-docking.zip' (Join-Path $deps 'imgui.zip') (Join-Path $deps 'imgui-src')

$reshadeInclude = (Get-ChildItem -Path (Join-Path $deps 'reshade-src') -Recurse -Filter 'reshade.hpp' -File | Select-Object -First 1).Directory.FullName
$dxcInclude = (Get-ChildItem -Path (Join-Path $deps 'dxc-src') -Recurse -Filter 'dxcapi.h' -File | Where-Object { $_.Directory.Name -eq 'dxc' } | Select-Object -First 1).Directory.Parent.FullName
$imguiInclude = (Get-ChildItem -Path (Join-Path $deps 'imgui-src') -Recurse -Filter 'imgui.h' -File | Select-Object -First 1).Directory.FullName
$dxcRuntimeDir = (Get-ChildItem -Path (Join-Path $deps 'dxc-bin') -Recurse -Filter 'dxcompiler.dll' -File | Where-Object { $_.FullName -match '[\\/]x64[\\/]' } | Select-Object -First 1).Directory.FullName

if (Test-Path $build) { Remove-Item -Recurse -Force -LiteralPath $build }

# 自动探测已安装的 Visual Studio 版本，避免硬编码单一代号导致不同 Runner / VS 版本配置失败
$cmakeGenArgs = @()
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (Test-Path $vswhere) {
    $vsMajor = (& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property catalog_productLineVersion | Select-Object -First 1)
    if ($vsMajor -eq '2022') {
        $cmakeGenArgs = @('-G', 'Visual Studio 17 2022')
    } elseif ($vsMajor -eq '2019') {
        $cmakeGenArgs = @('-G', 'Visual Studio 16 2019')
    }
}
Write-Host ("Configuring CMake (x64) " + ($cmakeGenArgs -join ' ') + "...")
& $cmakeExe -S $root -B $build @cmakeGenArgs -A x64 `
    "-DRESHADE_INCLUDE_DIR=$reshadeInclude" `
    "-DDXC_INCLUDE_DIR=$dxcInclude" `
    "-DDXC_RUNTIME_DIR=$dxcRuntimeDir" `
    "-DIMGUI_INCLUDE_DIR=$imguiInclude"
if ($LASTEXITCODE -ne 0) { Fail 'CMake 配置失败。' }

Write-Host 'Building all unit tests (Release)...'
& $cmakeExe --build $build --config Release --target clearview_tests -j
if ($LASTEXITCODE -ne 0) { Fail '单元测试编译失败。' }

Write-Host 'Running CTest suite...'
& $ctestExe --test-dir $build -C Release --output-on-failure
if ($LASTEXITCODE -ne 0) { Fail '单元测试未通过。' }

Write-Host 'Building WuWaClearView.addon64 (Release)...'
& $cmakeExe --build $build --config Release --target WuWaClearView -j
if ($LASTEXITCODE -ne 0) { Fail 'WuWaClearView.addon64 编译失败。' }

$addon = Get-ChildItem -Path $build -Recurse -Filter 'WuWaClearView.addon64' -File | Select-Object -First 1
if (-not $addon) { Fail '未找到编译产物 WuWaClearView.addon64。' }

Copy-Item $addon.FullName (Join-Path $dist 'WuWaClearView.addon64') -Force
Copy-Item (Join-Path $root 'WuWaClearView.ini') (Join-Path $dist 'WuWaClearView.ini') -Force
Copy-Item (Join-Path $dxcRuntimeDir 'dxcompiler.dll') (Join-Path $dist 'WuWaClearView.dxcompiler.dll') -Force
foreach ($doc in @('LICENSE', 'NOTICE')) {
    Copy-Item (Join-Path $root $doc) (Join-Path $dist $doc) -Force
}
foreach ($lic in @('LICENSE-LLVM.txt', 'LICENSE-MIT.txt', 'LICENSE-MS.txt')) {
    $srcLic = Get-ChildItem -Path (Join-Path $deps 'dxc-bin') -Recurse -Filter $lic -File | Select-Object -First 1
    if ($srcLic) { Copy-Item $srcLic.FullName (Join-Path $dist $lic) -Force }
}

Write-Host ''
Write-Host "BUILD SUCCEEDED! Output: $dist" -ForegroundColor Green
