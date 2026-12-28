<div align="center">

<img src="docs/banner.svg" alt="WuWaClearView Studio Banner" width="100%" />

<br />

<h3>Wuthering Waves Anti-Transparency Plugin (WuWaClearView)</h3>

<p>
  <strong>Zero-Setup Single-File EXE · Native DX12 + DLSS Frame Gen · Persistent DXIL Cache · Smart Menu Auto-Suspend</strong>
</p>

<p>
  <a href="https://github.com/deegrinde-rgb/WuWaClearView/actions/workflows/ci.yml">
    <img src="https://img.shields.io/github/actions/workflow/status/deegrinde-rgb/WuWaClearView/ci.yml?branch=main&style=for-the-badge&logo=githubactions&label=CI%20Build%20%26%2019%20Tests" alt="CI Build" />
  </a>
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-GPL--3.0--only-38BDF8?style=for-the-badge&logo=gnu" alt="GPL-3.0-only" />
  </a>
  <img src="https://img.shields.io/badge/DirectX-12%20Native-34D399?style=for-the-badge&logo=microsoft" alt="DirectX 12" />
  <img src="https://img.shields.io/badge/C%2B%2B20%20%2B%20.NET%206%20WPF-818CF8?style=for-the-badge&logo=cplusplus" alt="C++20 and WPF" />
  <img src="https://img.shields.io/badge/Platform-Windows%20x64-F59E0B?style=for-the-badge&logo=windows" alt="Windows x64" />
</p>

<p>
  <a href="README.md">简体中文</a> · <a href="docs/README_ZH_TW.md">繁體中文</a> · <strong>English</strong> · <a href="docs/README_JA.md">日本語</a> · <a href="docs/README_KO.md">한국어</a>
</p>

</div>

---

## 🌟 Overview

**WuWaClearView** is a derivative and extensively enhanced DirectX 12 ReShade add-on & desktop studio built upon [WuwaTFR v1.2.2](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover) (`GPL-3.0-only`).

Unlike DX11 model-importer frameworks (which force-downgrade Wuthering Waves to DirectX 11 and disable DLSS 3 Frame Generation, causing massive FPS drops), **WuWaClearView runs natively on DirectX 12** via structured DXIL shader analysis and strict `IDxcValidator` signing—keeping full framerate while adding six major quality-of-life innovations.

## ✨ Key Innovations

1. **Persistent DXIL Disk Shader Cache (`DiskShaderCache`)**
   - Atomically caches signed DXIL replacement bytecode and non-matching shader classifications to `%LOCALAPPDATA%\WuWaClearView\cache` with FNV-1a integrity verification and engine-tag isolation.
   - Eliminates redundant DXC disassembly/recompilation stutters across game restarts.
2. **Smart Character / Weapon Upgrade Menu Auto-Suspend (`MenuSceneTracker` + `PreserveZeroHide`)**
   - Solves the camera obstruction bug where character models block weapon close-up views on upgrade screens.
   - Detects full-screen menu LGUI text signatures with an 8-frame hysteresis debounce to instantaneously switch back to vanilla PSOs inside menus, complemented by an optional shader-level `PreserveZeroHide` (`fcmp fast ogt 0.0` + `select`) safeguard.
3. **Dual-Tier Anti-Fade & Soft Anti-Clip Hot-Swap (`AntiFadeMode`)**
   - Generates both `FullSolid (1.0)` and `SoftAntiClip (0.5)` DXC-validated pipelines in a single pass for millisecond in-game toggling (`F9`) without restart.
4. **Foreground Global Hotkeys, One-Click Photo Mode & Minimalist Toast**
   - `F8` toggles Photo Mode (`FullSolid` + `Hide UID` + `Disable Underwater Distortion`) and restores prior daily settings on second press; `F9` cycles tiers; `F10` toggles UID; `F7` toggles underwater distortion.
5. **WuWaClearView Studio (`.NET 6 WPF` All-in-One Companion)**
   - Auto-detects game path & version, guards native DX12 mode, offers one-click deploy / vault pause-to-vanilla / clean uninstall, visual hotkey recording, ReShade Chinese localization setup, two zero-dependency lightweight `.fx` clarity/sharpening shaders (`WuWa_ClearSharpen.fx`, `WuWa_ClearClarity.fx`), visual cache ratio diagnostics, and an integrated local VS Build Tools compiler.
6. **Strict Fail-Closed Verification & 19 Automated CTest Suites**
   - Zero memory reading/writing, zero anti-cheat bypass; any DXIL analysis or validation failure safely falls back to the original shader.

## 🚀 Quick Start (Zero-Setup EXE)

1. Download **`WuWaClearView-Setup-v1.2.0.exe`** from [Releases](https://github.com/deegrinde-rgb/WuWaClearView/releases/latest) — no archive extraction and no `.NET` runtime installation required.
2. Double-click to launch → click **"一键安装并生效" (One-Click Install)** — the installer automatically detects your game directory, restores native DX12, fetches and extracts the official ReShade (`Full Add-on Support`) `ReShade64.dll` directly from `reshade.me`, and deploys the plugin + Chinese UI configuration.
3. Launch Wuthering Waves normally via the official launcher.

## 🛠️ Build From Source

Prerequisites: Windows 10/11 (x64), Visual Studio 2022 (or Build Tools with C++ workload), and .NET 6.0 SDK.

```powershell
git clone https://github.com/deegrinde-rgb/WuWaClearView.git
cd WuWaClearView

# Build C++20 addon and run all 19 CTest suites (including live DXC 1.9 validation)
.\build_windows.ps1

# Build both the C++20 addon and the self-contained single-file installer (dist\WuWaClearView-Setup.exe)
.\build_studio_all.ps1
```

## 📜 License & Attribution

Licensed under **GNU General Public License v3.0 only (`GPL-3.0-only`)** as a derivative work of [WuwaTFR](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover). See [`LICENSE`](LICENSE) and [`NOTICE`](NOTICE) for full details.
