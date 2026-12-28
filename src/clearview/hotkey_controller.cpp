// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView (derived from WuwaTFR)

#include "clearview/hotkey_controller.hpp"

#include <cstdio>
#include <utility>

namespace wuwa_tfr::clearview {

HotkeyAction HotkeyAndPhotoController::PollEdges(bool foreground_active,
    bool photo_down, bool antifade_down, bool uid_down,
    bool underwater_down) noexcept {
  if (!foreground_active) {
    prev_down_ = {false, false, false, false};
    return HotkeyAction::None;
  }

  const std::array<bool, 4> now_down = {
      bindings_.photo_mode_vk > 0 && photo_down,
      bindings_.cycle_antifade_vk > 0 && antifade_down,
      bindings_.toggle_uid_vk > 0 && uid_down,
      bindings_.toggle_underwater_vk > 0 && underwater_down,
  };

  HotkeyAction triggered = HotkeyAction::None;
  if (now_down[0] && !prev_down_[0]) {
    triggered = HotkeyAction::TogglePhotoMode;
  } else if (now_down[1] && !prev_down_[1]) {
    triggered = HotkeyAction::CycleAntiFadeMode;
  } else if (now_down[2] && !prev_down_[2]) {
    triggered = HotkeyAction::ToggleUidHide;
  } else if (now_down[3] && !prev_down_[3]) {
    triggered = HotkeyAction::ToggleUnderwaterDistortion;
  }

  prev_down_ = now_down;
  return triggered;
}

FeatureSwitchState HotkeyAndPhotoController::TogglePhotoMode(
    const FeatureSwitchState& current) noexcept {
  if (!photo_mode_active_) {
    saved_before_photo_ = current;
    photo_mode_active_ = true;
    return {AntiFadeMode::FullSolid, true, true};
  }
  photo_mode_active_ = false;
  return saved_before_photo_;
}

void HotkeyAndPhotoController::ShowToast(
    std::string message, std::uint64_t now_ms,
    std::uint64_t duration_ms) noexcept {
  toast_text_ = std::move(message);
  toast_expire_ms_ = now_ms + duration_ms;
}

ToastMessage HotkeyAndPhotoController::CurrentToast(
    std::uint64_t now_ms) const {
  if (toast_text_.empty() || now_ms >= toast_expire_ms_) {
    return {false, {}, 0.0f};
  }
  const float remaining =
      static_cast<float>(toast_expire_ms_ - now_ms) / 1000.0f;
  return {true, toast_text_, remaining};
}

std::string FormatVirtualKeyName(int vk) {
  if (vk <= 0) return "Disabled";
  if (vk >= 0x70 && vk <= 0x87) {
    return "F" + std::to_string(vk - 0x70 + 1);
  }
  if ((vk >= '0' && vk <= '9') || (vk >= 'A' && vk <= 'Z')) {
    return std::string(1, static_cast<char>(vk));
  }
  switch (vk) {
    case 0x2D: return "Insert";
    case 0x2E: return "Delete";
    case 0x24: return "Home";
    case 0x23: return "End";
    case 0x21: return "PageUp";
    case 0x22: return "PageDown";
    case 0x60: return "Num0";
    case 0x61: return "Num1";
    case 0x62: return "Num2";
    case 0x63: return "Num3";
    case 0x64: return "Num4";
    case 0x65: return "Num5";
    case 0x66: return "Num6";
    case 0x67: return "Num7";
    case 0x68: return "Num8";
    case 0x69: return "Num9";
    case 0xDC: return "\\";
    default: {
      char buf[16]{};
      std::snprintf(buf, sizeof(buf), "VK_0x%02X", vk & 0xFF);
      return std::string(buf);
    }
  }
}

}  // namespace wuwa_tfr::clearview
