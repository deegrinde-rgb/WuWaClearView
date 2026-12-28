<div align="center">

<img src="docs/banner.svg" alt="WuWaClearView Studio Banner" width="100%" />

<br />

<h3>面向《鸣潮》的原生 DirectX 12 满帧视角反虚化引擎 · 一体化清视桌面工坊</h3>

<p>
  <strong>零 DX11 降级 · 完整保留 DLSS 帧生成 · DXIL 磁盘缓存 · 武器培养防挡镜头 · 一键鉴赏拍照</strong>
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
  <strong>简体中文</strong> · <a href="README_EN.md">English</a>
  &nbsp;&nbsp;|&nbsp;&nbsp;
  <a href="#-为什么选择-wuwaclearview">方案对比</a> ·
  <a href="#-六大核心自研增强">核心特性</a> ·
  <a href="#-系统架构与渲染管线">技术架构</a> ·
  <a href="#-快速开始">快速上手</a> ·
  <a href="#-游戏内快捷键速查">快捷键</a> ·
  <a href="#-常见问题-faq">FAQ</a>
</p>

</div>

---

## 🌟 为什么选择 WuWaClearView？

在《鸣潮》（Wuthering Waves）日常探索与近距离观摩角色建模时，当视角仰视或靠近角色，引擎会自动触发**网格抖动半透明虚化（Dithered Proximity Fade）**。

社区传统主流方案（如 `XXMI Launcher + WWMI + RabbitFX`）为了适配换装 Mod，通常必须将游戏**强制降级至 DirectX 11**——这会直接丢失 **DLSS 3 帧生成** 与 DX12 多线程渲染管线，在现代显卡上造成剧烈掉帧（实测 RTX 4070 Laptop 同场景下从 **173 FPS 暴跌至 49 FPS**，GPU 占用仅 38%）。

**WuWaClearView** 基于优秀开源项目 [WuwaTFR v1.2.2](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover)（`GPL-3.0-only`）深度重构与创新扩展，专为**追求极致满帧、不折腾换装启动器、注重拍照鉴赏与日常无痛体验**的玩家打造：

| 对比维度 | 游戏原版 | DX11 换装生态 (WWMI / RabbitFX) | 上游 WuwaTFR v1.2.2 | **WuWaClearView Studio (本项目)** |
| :--- | :---: | :---: | :---: | :---: |
| **原生 DX12 + DLSS 帧生成** | ✅ 满帧 | ❌ 强制降级 DX11（掉帧严重） | ✅ 满帧 | ✅ **满帧零降级** |
| **无需第三方启动器** | ✅ | ❌ 每次需经专用启动器 | ✅ | ✅ **官方启动器直接进** |
| **持久化 DXIL 磁盘缓存** | — | ❌ | ❌ 每次重启重编译 | ✅ **毫秒直载（实测 1,700+ PS 缓存）** |
| **武器/角色培养防挡镜头** | ✅ | ⚠️ 依赖手动开关 | ❌ 培养页易挡武器特写 | ✅ **LGUI 智能检测自动暂停 + 零值保护** |
| **双档位防穿模热切换** | ❌ | ⚠️ 仅开关 | ❌ 仅 1.0 全实心 | ✅ **全实心 (`1.0`) / 柔和防穿模 (`0.5`) 毫秒切换** |
| **一键鉴赏模式 + 中文提示** | ❌ | ⚠️ 需多键组合 | ❌ 无全局快捷键 | ✅ **`F8` 一键全开 + 1.8s 极简中文 Toast** |
| **图形化桌面管理工坊** | — | ✅ | ❌ 需手动放 DLL / 改 INI | ✅ **一体化暗夜 WPF Studio + 自研轻滤镜** |

---

## ✨ 六大核心自研增强

### 1. ⚡ 持久化 DXIL 补丁磁盘缓存 (`DiskShaderCache`)
- 首次扫描并经 `IDxcValidator` 签名校验通过的替代 DXIL 字节码，以及非目标着色器的快速跳过结果，均通过 **原子落盘 + FNV-1a 校验和 + 版本标签隔离** 持久化保存在 `%LOCALAPPDATA%\WuWaClearView\cache`。
- 实测日常游玩覆盖 **1,712 个 Pixel Shader（其中 567 个命中反虚化补丁，仅占 ~32 MB）**；二次重启游戏零重复 DXC 反汇编，大幅消除进图与切换角色瞬间的着色器卡顿。

### 2. 🧠 角色 / 武器培养页自动暂停反虚化 (`MenuSceneTracker` + `PreserveZeroHide`)
- **彻底解决《鸣潮》角色 → 武器 → 培养页面角色模型遮挡武器特写镜头的痛点！**
- **第一道防线（零重编译无缝切换）**：通过检测全屏菜单特有的 LGUI UI 文本归一化包围盒（`TopLeftMenuHeader`、`TopRightCurrencyBar`、`LeftMenuPanelText` 等）并配合 **8 帧滞后防抖状态机**，进入角色/武器/背包等培养菜单时自动瞬时切回游戏原生 PSO，退出菜单立刻恢复清视反虚化。
- **第二道防线（可选 Shader 级兜底）**：支持开启 `PreserveZeroHide=1`，在 DXIL 层插入 `fcmp fast ogt 0.0` + `select`，保留引擎显式写入 `0.0` 隐藏角色时的语义，只拦截半透明区间。

### 3. 🎚️ 双档位虚化保底 / 防穿模热切换 (`AntiFadeMode`)
- 一次 DXC 反汇编同步生成两套经官方 `IDxcValidator` 严格签名校验的替代管线：
  - **档位 `1` · 完全实心 (`1.000000e+00`)**：彻底消除所有相机近距虚化网格（默认）。
  - **档位 `2` · 柔和防穿模 (`5.000000e-01`)**：约 78% 柔和透视保底，在极端贴墙或镜头钻入角色内部时有效缓解近裁剪面黑洞穿帮。
  - **档位 `0` · 关闭原版**：瞬间还原游戏原生管线。
- 无需重启，游戏内按 `F9` **毫秒级热切换**。

### 4. 📸 游戏内全局快捷键 + 一键「鉴赏 / 拍照模式」 + 中文 Toast
- 仅当《鸣潮》处于前台焦点窗口时采用边沿触发，切窗聊天零误触。
- 按下 **`F8`** 一键开启「鉴赏/拍照模式」（自动联动：`完全实心反虚化` + `隐藏右下角 UID` + `移除水下马赛克`），再按一次精准恢复切换前的日常配置，并在右上角弹出 1.8 秒极简半透明中文状态浮层。

### 5. 🖥️ WuWaClearView Studio — 一体化暗夜清视桌面工坊 (`.NET 6 WPF`)
告别手动拷贝文件与记事本改配置，一个现代化桌面端搞定全生命周期：
- **自动环境探测与 DX12 守护**：自动定位《鸣潮》目录与客户端版本，一键检测并清除残留的 `-dx11` 启动参数；大版本更新时自动弹出提醒。
- **一键部署 / 保险箱暂停 / 纯净卸载**：联机或版本大更排查时一键暂存切回 100% 原版，随后一键无损恢复。
- **画质通透与 ReShade 中文化工坊**：一键开启 ReShade 简体中文界面（自动配置微软雅黑防方块字），集成两款零外部依赖自研轻量 `.fx` 滤镜：
  - [`WuWa_ClearSharpen.fx`](shaders/WuWa_ClearSharpen.fx) — 对比度自适应锐化（抵消 TAA / DLSS 软糊感，几乎零开销）
  - [`WuWa_ClearClarity.fx`](shaders/WuWa_ClearClarity.fx) — 轻度通透去灰 + 肤色保护型自然鲜明度
  - 安全 `Engine.ini` 清晰度伴侣（去动态模糊 / 去边缘色差 / 16x 各向异性过滤，首次修改自动备份、随时一键还原）
- **可视化磁盘缓存管家与本地编译工坊**：直观堆叠进度条展示缓存命中率、自动解析 `ReShade.log` & `diagnostic_report.txt`，并支持在软件内直接一键重编译 C++20 源码 + 运行全部 19 项单元测试。

### 6. 🛡️ 结构化 Fail-Closed 安全架构与实时诊断仪表盘
- 严格继承上游 **零内存读写、零代码注入、零特征码硬编码** 的设计哲学，仅在标准 DirectX 12 ReShade 插件层工作。
- 任何 DXIL 分析异常或 `IDxcValidator` 校验未通过均自动 **Fail-Closed 退回原版着色器**，绝不导致黑屏或渲染损坏；游戏内可一键导出 `diagnostic_report.txt` 辅助排查版本兼容状态。

---

## 🏗️ 系统架构与渲染管线

```mermaid
flowchart LR
    subgraph Studio["WuWaClearView Studio (.NET 6 WPF)"]
        S1["环境探测 & DX12 守护"]
        S2["一键部署 / 保险箱切原版"]
        S3["可视化配置 & 滤镜中文化"]
        S4["缓存比例监控 & 本地编译"]
    end

    subgraph Runtime["《鸣潮》DirectX 12 进程 (ReShade 6.8+ Full Add-on 宿主)"]
        R1["on_create_pipeline<br/>拦截 Pixel Shader DXIL"]
        R2{"DiskShaderCache<br/>FNV-1a 本地缓存命中?"}
        R3["结构化 DXIL 静态分析<br/>FadePrimitive + PreFadeFmin"]
        R4["DXC 1.9 双档改写与签名<br/>FullSolid (1.0) & Soft (0.5)"]
        R5["MenuSceneTracker<br/>LGUI 文本包围盒 + 8 帧防抖"]
        R6["on_bind_pipeline<br/>毫秒级动态路由 PSO"]
    end

    Studio -- "同步 WuWaClearView.ini / ReShade.ini / .fx" --> Runtime
    R1 --> R2
    R2 -- "命中 (~微秒)" --> R6
    R2 -- "未命中" --> R3 --> R4 -- "原子落盘" --> R2
    R4 --> R6
    R5 -- "全屏菜单暂停 / 大世界生效" --> R6
```

---

## 🎮 游戏内快捷键速查

> 所有快捷键均可在 **WuWaClearView Studio → 反虚化与快捷键** 页面直接按键录制自定义，或按 `Backspace` 禁用。

| 默认按键 | 功能说明 | 触发反馈 |
| :---: | :--- | :--- |
| **`F8`** | **一键开关「鉴赏 / 拍照模式」**（联动开启完全实心 + 隐藏 UID + 去水下马赛克，再次按下恢复日常配置） | 右上角中文 Toast 提示 |
| **`F9`** | **循环切换反虚化档位**（`完全实心 1.0` → `柔和防穿模 0.5` → `原版关闭`） | 毫秒热切 + Toast 提示 |
| **`F10`** | **独立开关隐藏右下角 UID** | 实时生效 + Toast 提示 |
| **`F7`** | **独立开关移除水下模糊马赛克** | 实时生效 + Toast 提示 |
| **`Home`** | 打开 / 关闭 ReShade 内置面板（查看实时健康诊断仪表盘与微调滤镜） | ReShade 简体中文面板 |

---

## 🚀 快速开始

### 方式一：下载 Release 预编译包（推荐日常使用）

1. 前往本仓库 [Releases](https://github.com/deegrinde-rgb/WuWaClearView/releases) 页面下载最新的 `WuWaClearView-Studio-v*.zip` 并解压到任意英文或中文目录。
2. 前往 ReShade 官网 [reshade.me](https://reshade.me/) 下载 **ReShade (`with full add-on support` 版本)**（本开源仓库遵循合规原则，不直接内置第三方 ReShade 二进制）：
   - 将提取出的 `dxgi.dll` 放到解压目录的 `runtime\dxgi.dll`（或先用 ReShade 安装器选择《鸣潮》`Client-Win64-Shipping.exe` 的 DirectX 12 模式）。
3. 双击运行 **`WuWaClearViewStudio.exe`**：
   - 自动识别你的《鸣潮》安装目录 → 点击 **「一键部署 / 更新」** → 直接用官方启动器启动游戏即可享受满帧清视体验！

### 方式二：从源码一键全量构建（开发者 / 审计党）

#### 环境要求
- Windows 10 / 11 (x64)
- Visual Studio 2022 或 Visual Studio 2022 Build Tools（含 C++ 桌面开发与 Windows SDK）
- [.NET 6.0 SDK](https://dotnet.microsoft.com/download/dotnet/6.0)（用于编译 WPF Studio 桌面端）

#### 构建命令

```powershell
# 1. 克隆仓库
git clone https://github.com/deegrinde-rgb/WuWaClearView.git
cd WuWaClearView

# 2. 仅构建 C++20 插件并运行全部 19 项 CTest 单元测试（自动拉取固定版本依赖）
.\build_windows.ps1

# 3. 一键全量构建 C++20 插件 + WuWaClearView Studio 桌面端
.\build_studio_all.ps1

# 可选：若本地已有官方 ReShade dxgi.dll，可一并打入本地 runtime/
.\build_studio_all.ps1 -ReShadeDxgiPath "path\to\dxgi.dll"
```

构建完成后，全部产物位于 `dist\WuWaClearView\`（独立插件包）和 `dist\WuWaClearViewStudio\`（一体化桌面端）。

---

## 🧪 自动化验证与单元测试

项目内置 **19 项 CTest 单元测试**（每次 Push / PR 由 GitHub Actions 自动验证），涵盖：
- `disk_shader_cache_tests`：磁盘原子落盘、FNV-1a 校验篡改检测、版本隔离
- `menu_scene_detector_tests`：角色/武器培养菜单识别、大世界 HUD 排除与 8 帧防抖滞后
- `hotkey_and_photo_mode_tests`：边沿触发、组合模式进入与状态无损回滚
- `complete_dxil_validation_tests` & `multi_tier_patch_tests`：基于真实 Microsoft DXC `v1.9.2602.24` 的 `IDxcAssembler` + `IDxcValidator` 完整字节码签名校验
- 以及 DXIL 词法分析、虚化原语识别、前置 fmin 追踪、UID / 水下扭曲匹配等全套回归测试。

---

## ❓ 常见问题 (FAQ)

<details>
<summary><strong>Q1：为什么进入武器培养页时角色不再挡镜头了？如果以后游戏改 UI 怎么办？</strong></summary>

`WuWaClearView` 采用双防线设计：默认开启的 `AutoMenuSuspend=1` 会依据全屏菜单的 LGUI UI 文本布局特征自动在菜单期间暂停反虚化；若未来游戏大改菜单界面布局，你还可以在 Studio 里额外勾选「保留引擎显式零值隐藏保护 (`PreserveZeroHide`)」作为 Shader 级兜底，或随时按 `F9` 手动切换。
</details>

<details>
<summary><strong>Q2：为什么必须使用 ReShade <code>with full add-on support</code> 版本？</strong></summary>

普通版 ReShade 在检测到联机游戏流量时会自动禁用深度缓冲和部分插件 API；只有官方带完整 Add-on 支持的版本才能允许 `WuWaClearView.addon64` 合法注册 D3D12 `create_pipeline` / `bind_pipeline` 回调。
</details>

<details>
<summary><strong>Q3：打开 ReShade 界面全是中文方块乱码怎么办？</strong></summary>

在 `WuWaClearView Studio` 的 **「画质通透与中文化」** 页面勾选「开启 ReShade 简体中文界面」并点击应用，程序会自动为 `ReShade.ini` 写入 `Language=zh-CN` 与微软雅黑字体配置，重启游戏即刻恢复清爽中文界面。
</details>

<details>
<summary><strong>Q4：游戏大版本更新后，旧的磁盘缓存会引起闪退或花屏吗？</strong></summary>

不会。缓存键基于原始 Pixel Shader 字节码哈希与插件引擎版本标签生成，并经过 FNV-1a 完整性校验；同时 `WuWaClearView Studio` 会自动检测客户端版本变化并提醒你按需一键清空旧缓存。
</details>

---

## ⚠️ 免责与安全声明

- 本项目仅供个人学习 DirectX 12 / DXIL 图形渲染管线及单人游戏视觉观摩体验研究使用。
- 本项目**绝不包含**任何进程内存读写、游戏逻辑修改或反作弊绕过代码，严格工作在 ReShade 标准图形管线回调层。
- 尽管如此，任何第三方图形钩子工具均请自行评估游戏厂商服务条款并承担相应风险。
- **隐私提醒**：在社交媒体或 Issue 分享游戏截图或录像时，请务必使用 `F10` 隐藏或手动遮挡屏幕右下角个人 UID！

---

## 🙏 致谢与开源许可

- 核心 DXIL 结构化分析框架派生自开源项目 **[WuwaTFR](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover)** (`v1.2.2`, `GPL-3.0-only`)，向原作者致以诚挚敬意！
- 感谢 **[ReShade](https://reshade.me/)** (Patrick Mours)、**[Dear ImGui](https://github.com/ocornut/imgui)** (Omar Cornut) 以及 **[Microsoft DirectX Shader Compiler (DXC)](https://github.com/microsoft/DirectXShaderCompiler)** 开源社区。
- 本项目严格遵循 **GNU General Public License v3.0 only (`GPL-3.0-only`)** 开源，详见 [`LICENSE`](LICENSE) 与 [`NOTICE`](NOTICE)。

<div align="center">
  <sub>如果这个项目帮你找回了原生 DX12 的丝滑满帧与澄澈视野，欢迎点一颗 ⭐ Star 支持！</sub>
</div>
