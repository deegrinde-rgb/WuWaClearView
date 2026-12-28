# 更新日志 (Changelog)

本项目遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/) 规范与语义化版本控制。

## [1.2.0] - 2026-12-28

### 新增 (Added)
- **WuWaClearView Studio 桌面端一体化清视工坊（.NET 6 WPF）**：
  - 自动探测《鸣潮》多盘符客户端目录、当前版本号与 `DX12` 运行状态（一键清理残留的 `-dx11` 启动参数）。
  - 一键部署 / 暂停切回纯净原版（保险箱暂存）/ 纯净卸载，无需手动搬运 DLL 或修改 `.ini`。
  - 图形化配置反虚化档位、菜单智能防挡镜头开关、自定义快捷键可视化录制与 3 套场景预设（日常探索 / 极致摄影 / 柔和防穿模）。
  - **画质通透与中文化工坊**：一键开启 ReShade 简体中文界面（微软雅黑防方块字），内置两款零外部依赖自研轻量 `.fx` 滤镜（`WuWa_ClearSharpen.fx` 对比度自适应锐化 + `WuWa_ClearClarity.fx` 肤色保护通透去灰）与安全 `Engine.ini` 清晰度伴侣（修改前自动备份、随时还原）。
  - **DXIL 磁盘缓存管家与健康体检**：可视化堆叠比例条呈现已打补丁 PS 与快速跳过 PS 占比，一键清理缓存与解析 `ReShade.log` / `diagnostic_report.txt`。
  - **本地编译工坊**：联动本机 Visual Studio 2022 Build Tools，软件内一键重编译 C++20 插件、运行全部 19 项 CTest 单元测试并热同步内置包。
- **自定义高辨识度星声光学棱镜图标**：多尺寸 `256/128/64/48/32/16px` `.ico` 与应用标题栏/任务栏统一视觉识别。
- **GitHub Actions CI/CD 流水线**：自动完成 C++20 插件编译、19 项单元测试校验与 WPF Studio 打包发布。

### 修复 (Fixed)
- **角色 / 武器培养页面角色模型遮挡武器特写镜头**：
  - 新增 `MenuSceneTracker`（基于 LGUI UI 文本归一化包围盒识别全屏菜单，8 帧滞后防抖）并在菜单界面内自动无缝暂停反虚化、切回游戏原版 PSO。
  - 同步提供可选 Shader 级 `PreserveZeroHide` 兜底策略（DXIL `fcmp fast ogt 0.0` + `select` 保留引擎显式零值隐藏语义）。

## [1.1.0] - 2026-12-25

### 新增 (Added)
- **持久化磁盘 DXIL 补丁缓存 (`DiskShaderCache`)**：验证通过的补丁字节码与非目标着色器判定结果原子落盘至 `%LOCALAPPDATA%\WuWaClearView\cache`（带 FNV-1a 校验和与版本标签隔离），消除重启游戏后的重复反汇编卡顿。
- **双档位反虚化与柔和防穿模模式 (`AntiFadeMode`)**：一次反汇编同步生成 `FullSolid (1.0)` 与 `SoftAntiClip (0.5)` 两档经 `IDxcValidator` 签名校验的替代管线，游戏内毫秒级热切。
- **全局前台快捷键与一键鉴赏/拍照模式 (`HotkeyController`)**：默认 `F8` 一键鉴赏、`F9` 切档、`F10` 藏 UID、`F7` 去水下马赛克，附带 1.8 秒右上角无干扰中文 Toast 提示。
- **实时健康诊断仪表盘**：支持在 ReShade 面板实时查看缓存命中率、PSO 替换统计与导出 `diagnostic_report.txt`。

## [1.0.0] - 2026-12-24

### 新增 (Added)
- 基于上游开源项目 [WuwaTFR v1.2.2](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover)（`GPL-3.0-only`）建立 `WuWaClearView` 独立 C++20 DX12 ReShade 插件工程与完整本地构建测试流水线。
