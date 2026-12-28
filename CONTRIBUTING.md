# 贡献指南 (Contributing Guide)

感谢你对 **WuWaClearView** 的关注！欢迎提交 Issue、文档改进、新的滤镜预设或 C++20 / WPF 代码 PR。

## 工程目录导览

```text
WuWaClearView/
├── src/                         # C++20 DX12 ReShade 插件核心源码
│   ├── addon.cpp                # ReShade 入口、全生命周期注册与渲染钩子
│   ├── fade_primitive_detector* # 结构化 DXIL 相机虚化原语识别
│   ├── pre_fade_fmin_analysis*  # 前置 fmin / alpha 计算追踪与补丁定位
│   ├── target_dither_bypass*    # DXIL 文本精确补丁（含 PreserveZeroHide 支持）
│   ├── dxc_bridge.*             # DXC 1.9.2602.24 反汇编、汇编与 IDxcValidator 签名验证
│   ├── uid_hide_*               # LGUI 文本检测与右下角 UID 隐藏
│   ├── underwater_distortion_*  # 水下后处理扭曲马赛克剔除
│   └── clearview/               # WuWaClearView 自研增强子系统
│       ├── disk_shader_cache.*  # 持久化磁盘 DXIL 缓存（原子落盘 + FNV-1a）
│       ├── clearview_fade_runtime.* # 双档位（实心/柔和）替代管线运行时
│       ├── menu_scene_detector.*    # 角色/武器培养菜单智能识别与防抖状态机
│       ├── hotkey_controller.*      # 前台窗口边沿触发快捷键与一键鉴赏模式
│       └── clearview_module.*       # INI 持久化、中文 ImGui 诊断面板与 Toast 浮层
├── tests/                       # 19 项 CTest 单元测试（含真实 DXC 签名校验测试）
├── shaders/                     # 自研零外部依赖轻量 ReShade .fx 滤镜
├── studio/                      # WuWaClearView Studio (.NET 6 WPF 桌面端)
├── docs/                        # 视觉资产（Banner SVG、高清 Logo）
├── build_windows.ps1            # 自动拉取固定版本依赖并编译插件 + 跑全套 CTest
└── build_studio_all.ps1         # 一键构建插件 + Studio 一体化发行目录
```

## 本地构建与测试环境要求

- **操作系统**：Windows 10 / 11 (x64)
- **C++ 工具链**：Visual Studio 2022 或 Visual Studio 2022 Build Tools（勾选「使用 C++ 的桌面开发」与 Windows 10/11 SDK），支持通过 `vswhere.exe` 自动探测
- **CMake**：3.20+（VS Build Tools 自带或全局安装）
- **.NET SDK**：.NET 6.0 SDK（仅编译 `studio/` 时需要）

### 一键编译插件并运行 19 项单元测试

```powershell
.\build_windows.ps1
```

### 一键构建插件 + Studio 桌面端

```powershell
.\build_studio_all.ps1
```

> 如需在本地把官方 ReShade (`with full add-on support`) 核心一同打包进 `dist\WuWaClearViewStudio\runtime\`，请自行从 [reshade.me](https://reshade.me/) 获取 `dxgi.dll` 并放入 `_vendor_reshade\dxgi.dll`（已被 `.gitignore` 忽略），或传入 `-ReShadeDxgiPath <路径>`。

## 开发规范与安全底线

1. **DXIL 浮点精确性**：LLVM 3.7 / DXIL 文本补丁中插入的 `float` 常量必须是精确可表示的 IEEE-754 单精度字面量（如 `1.000000e+00`、`5.000000e-01`），所有改动必须通过 `complete_dxil_validation_tests` 与 `multi_tier_patch_tests` 的真实 `IDxcValidator` 签名校验。
2. **严格遵守安全边界**：严禁引入任何游戏内存读写、进程注入绕过或反作弊对抗逻辑；所有特性必须停留在标准图形管线 / ReShade API 层面。
3. **二进制零提交**：切勿向 Git 提交 `*.dll`、`*.addon64`、`*.exe`、`_deps/` 或 `_vendor_reshade/`。
4. **开源许可**：所有新增源码文件均遵循本仓库的 **`GPL-3.0-only`** 协议。
