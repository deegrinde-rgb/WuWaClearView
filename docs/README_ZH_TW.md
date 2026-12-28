<div align="center">

<img src="banner.svg" alt="WuWaClearView Banner" width="100%" />

<br />

<h3>鳴潮視角反虛化外掛（WuWaClearView）</h3>

<p>
  <strong>下載單檔 EXE 一鍵安裝生效 · 原生 DX12 + DLSS 滿幀 · DXIL 磁碟快取 · 武器培養防擋鏡頭</strong>
</p>

<p>
  <a href="https://github.com/deegrinde-rgb/WuWaClearView/actions/workflows/ci.yml">
    <img src="https://img.shields.io/github/actions/workflow/status/deegrinde-rgb/WuWaClearView/ci.yml?branch=main&style=for-the-badge&logo=githubactions&label=CI%20Build%20%26%2019%20Tests" alt="CI Build" />
  </a>
  <a href="../LICENSE">
    <img src="https://img.shields.io/badge/License-GPL--3.0--only-38BDF8?style=for-the-badge&logo=gnu" alt="GPL-3.0-only" />
  </a>
  <img src="https://img.shields.io/badge/DirectX-12%20Native-34D399?style=for-the-badge&logo=microsoft" alt="DirectX 12" />
  <img src="https://img.shields.io/badge/Platform-Windows%20x64-60A5FA?style=for-the-badge&logo=windows" alt="Windows x64" />
</p>

<p>
  <a href="../README.md">简体中文</a> · <strong>繁體中文</strong> · <a href="../README_EN.md">English</a> · <a href="README_JA.md">日本語</a> · <a href="README_KO.md">한국어</a>
</p>

</div>

---

## 🌟 簡介

**WuWaClearView（鳴潮視角反虛化外掛）** 基於開源專案 [WuwaTFR v1.2.2](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover)（`GPL-3.0-only`）深度重構與創新擴展。

與傳統 DX11 換裝框架（需強制降級 DX11 並遺失 DLSS 3 幀生成、造成幀率暴跌）不同，本專案完全運作於 **原生 DirectX 12** 渲染管線，透過結構化 DXIL 靜態分析與官方 `IDxcValidator` 簽章校驗移除鏡頭近距虛化，並提供**零門檻單檔 `.exe` 一鍵安裝器**。

## ✨ 核心特色

1. **零門檻單檔 EXE 一鍵安裝**：無須解壓、免安裝 `.NET` 執行階段；自動透過登錄檔與全磁碟偵測《鳴潮》目錄、自動切回原生 DX12，並自動從 ReShade 官網無損擷取官方簽章 `Full Add-on Support` 核心。
2. **持久化 DXIL 磁碟快取 (`DiskShaderCache`)**：驗證通過的替換著色器原子寫入 `%LOCALAPPDATA%\WuWaClearView\cache`（附 FNV-1a 校驗與版本隔離），重啟遊戲免重複反組譯卡頓。
3. **角色／武器培養頁面防擋鏡頭 (`MenuSceneTracker`)**：透過 LGUI 全螢幕選單特徵辨識搭配 8 幀防抖狀態機，進入培養介面自動暫停反虛化，徹底解決武器強化特寫被角色遮擋的問題。
4. **雙檔位防穿模即時熱切換 (`F9`)**：遊戲內毫秒級切換 **完全實心 (`1.0`)**、**柔和防穿模 (`0.5`)** 與 **原版關閉**。
5. **一鍵拍照鑑賞模式 (`F8`) + 無干擾浮層**：一鍵聯動開啟完全實心 + 隱藏右下角 UID + 移除水下馬賽克，再按一次精準恢復日常設定。
6. **輕量通透濾鏡 & 一鍵暫停切回純淨原版**：內建兩款零外部相依自研 `.fx` 濾鏡（`WuWa_ClearSharpen.fx` / `WuWa_ClearClarity.fx`）與安全 `Engine.ini` 清晰度設定，大版本更新前可一鍵隔離切回 100% 純淨原版。

## 🚀 快速開始

1. 前往 [Releases 最新版本頁面](https://github.com/deegrinde-rgb/WuWaClearView/releases/latest) 下載 **`WuWaClearView-Setup-v1.2.0.exe`**。
2. 雙擊執行 → 點擊 **「一键安装并生效」**。
3. 透過官方啟動器正常進入《鳴潮》即可生效！

## 🎮 遊戲內快捷鍵

| 預設按鍵 | 功能說明 |
| :---: | :--- |
| **`F8`** | 一鍵開關「鑑賞／拍照模式」（完全實心 + 隱藏 UID + 去水下馬賽克） |
| **`F9`** | 循環切換反虛化檔位（`完全實心 1.0` → `柔和防穿模 0.5` → `關閉`） |
| **`F10`** | 獨立開關隱藏右下角 UID |
| **`F7`** | 獨立開關移除水下模糊馬賽克 |
| **`Home`** | 開啟／關閉 ReShade 內建面板 |

## ⚠️ 安全與授權聲明

- 本專案嚴格運作於標準 DirectX 12 / ReShade 渲染管線回呼層，**不含任何記憶體讀寫或反作弊繞過程式碼**；分享遊戲截圖或影片時請記得使用 `F10` 隱藏右下角 UID。
- 作為 [WuwaTFR](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover) 之衍生作品，本專案遵循 **GNU General Public License v3.0 only (`GPL-3.0-only`)**，詳見 [`LICENSE`](../LICENSE) 與 [`NOTICE`](../NOTICE)。
