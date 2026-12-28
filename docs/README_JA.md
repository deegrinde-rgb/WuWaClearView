<div align="center">

<img src="banner.svg" alt="WuWaClearView Banner" width="100%" />

<br />

<h3>『鳴潮』ネイティブ DirectX 12 透過フィルター解除プラグイン（WuWaClearView）</h3>

<p>
  <strong>単一 EXE でワンクリック導入 · ネイティブ DX12 + DLSS フレーム生成維持 · DXIL ディスクキャッシュ · 強化画面カメラ遮蔽防止</strong>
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
  <a href="../README.md">简体中文</a> · <a href="README_ZH_TW.md">繁體中文</a> · <a href="../README_EN.md">English</a> · <strong>日本語</strong> · <a href="README_KO.md">한국어</a>
</p>

</div>

---

## 🌟 概要

**WuWaClearView** は、オープンソースプロジェクト [WuwaTFR v1.2.2](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover)（`GPL-3.0-only`）をベースに大幅な機能拡張を行った『鳴潮（Wuthering Waves）』向け **ネイティブ DirectX 12 透過フィルター解除プラグイン＆ワンクリック導入ツール** です。

DX11 への強制ダウングレードによって DLSS 3 フレーム生成が失われる従来の Mod ローダー方式とは異なり、**ネイティブ DirectX 12 のまま最高フレームレートを維持**しながら、カメラ接近時のディザー透過を綺麗に解除します。

## ✨ 主な機能

1. **ゼロ設定・単一 EXE ワンクリック導入**：解凍・`.NET` ランタイム導入・手動 DLL 配置は一切不要。ゲームの自動検出、ネイティブ DX12 への復帰、公式 `reshade.me` からの ReShade (`Full Add-on Support`) 自動取得＆抽出をワンクリックで完結します。
2. **永続化 DXIL ディスクキャッシュ (`DiskShaderCache`)**：`IDxcValidator` で署名検証済みの置換シェーダーを `%LOCALAPPDATA%\WuWaClearView\cache` へ保存（FNV-1a 検証付き）し、再起動後のシェーダースタッターを大幅に削減します。
3. **キャラ／武器強化画面の自動一時停止 (`MenuSceneTracker`)**：LGUI メニュー領域を 8 フレームのデバウンス付きで自動判定し、武器強化画面でキャラモデルがカメラを遮る問題を完全に解消します。
4. **2 段階防貫通ホットスワップ (`F9`)**：ゲーム再起動なしで **完全不透明 (`1.0`)** ／ **ソフト防貫通 (`0.5`)** ／ **OFF（純正）** をミリ秒単位で切替可能。
5. **ワンクリック撮影モード (`F8`) & トースト通知**：`F8` ひとつで「完全不透明 + 右下 UID 非表示 + 水中歪み解除」を一括適用し、再押下で元の設定へ戻します。
6. **軽量クリアフィルター & ワンクリック純正退避**：外部依存ゼロの軽量 `.fx` フィルター（シャープ化・クリア化）を同梱し、大型アップデート前にはワンクリックで純正環境へ隔離復帰できます。

## 🚀 クイックスタート

1. [Releases 最新版](https://github.com/deegrinde-rgb/WuWaClearView/releases/latest) から **`WuWaClearView-Setup-v1.2.0.exe`** をダウンロードします。
2. ダブルクリックして起動し、**「一键安装并生效」（ワンクリック導入）** をクリックします。
3. 公式ランチャーから通常どおり『鳴潮』を起動するだけで有効になります。

## 🎮 ゲーム内ショートカットキー

| デフォルトキー | 機能 |
| :---: | :--- |
| **`F8`** | 撮影モード一括切替（完全不透明 + UID 非表示 + 水中歪み解除） |
| **`F9`** | 透過解除モード切替（`完全不透明 1.0` → `ソフト防貫通 0.5` → `OFF`） |
| **`F10`** | 右下 UID 非表示の個別切替 |
| **`F7`** | 水中モザイク／歪み解除の個別切替 |
| **`Home`** | ReShade オーバーレイ開閉 |

## ⚠️ 注意事項・ライセンス

- 本ツールは標準的な DirectX 12 / ReShade 描画パイプライン層のみで動作し、**メモリ読み書きやアンチチート回避コードは一切含みません**。SNS 等にスクリーンショットを投稿する際は `F10` 等で UID を隠すことを推奨します。
- 本プロジェクトは [WuwaTFR](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover) の派生物として **GNU General Public License v3.0 only (`GPL-3.0-only`)** で公開されています（[`LICENSE`](../LICENSE)・[`NOTICE`](../NOTICE)）。
