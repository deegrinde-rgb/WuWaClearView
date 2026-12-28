// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView (derived from WuwaTFR)

#pragma once

#include <array>
#include <cstdint>
#include <string>

#include "clearview/fade_mode.hpp"

namespace wuwa_tfr::clearview {

struct HotkeyBindings {
  int photo_mode_vk = 0x77;        // F8: 一键鉴赏/拍照组合模式
  int cycle_antifade_vk = 0x78;    // F9: 循环切换反虚化档位
  int toggle_uid_vk = 0x79;        // F10: 单独切换隐藏 UID
  int toggle_underwater_vk = 0x76; // F7: 单独切换去水下马赛克
};

enum class HotkeyAction : std::uint8_t {
  None = 0,
  TogglePhotoMode,
  CycleAntiFadeMode,
  ToggleUidHide,
  ToggleUnderwaterDistortion,
};

struct FeatureSwitchState {
  AntiFadeMode antifade_mode = AntiFadeMode::FullSolid;
  bool hide_uid = false;
  bool hide_underwater = false;
};

struct ToastMessage {
  bool visible = false;
  std::string text;
  float remaining_seconds = 0.0f;
};

// 纯逻辑快捷键与「一键鉴赏/拍照模式」状态机，便于无 Win32 依赖的单元测试
class HotkeyAndPhotoController {
 public:
  void set_bindings(const HotkeyBindings& bindings) noexcept {
    bindings_ = bindings;
  }

  const HotkeyBindings& bindings() const noexcept { return bindings_; }

  bool photo_mode_active() const noexcept { return photo_mode_active_; }

  // 采样 4 个键位的当前按下状态；仅在游戏处于前台且发生 0->1 上升沿时触发动作
  HotkeyAction PollEdges(bool foreground_active, bool photo_down,
      bool antifade_down, bool uid_down, bool underwater_down) noexcept;

  // 切换一键鉴赏/拍照模式：开启时备份当前状态并全开；关闭时恢复之前状态
  FeatureSwitchState TogglePhotoMode(const FeatureSwitchState& current) noexcept;

  // 当用户在面板中手动改动任一开关时，退出「鉴赏模式」锁定标记避免状态错位
  void ClearPhotoModeOverride() noexcept { photo_mode_active_ = false; }

  // Toast 浮层状态管理
  void ShowToast(std::string message, std::uint64_t now_ms,
      std::uint64_t duration_ms = 1800) noexcept;
  ToastMessage CurrentToast(std::uint64_t now_ms) const;

 private:
  HotkeyBindings bindings_{};
  std::array<bool, 4> prev_down_{false, false, false, false};

  bool photo_mode_active_ = false;
  FeatureSwitchState saved_before_photo_{};

  std::string toast_text_;
  std::uint64_t toast_expire_ms_ = 0;
};

// 将常用 Windows 虚拟键码格式化为可读名称（例如 0x77 -> "F8"）
std::string FormatVirtualKeyName(int vk);

}  // namespace wuwa_tfr::clearview
