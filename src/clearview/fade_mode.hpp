// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView (derived from WuwaTFR)

#pragma once

#include <cstdint>
#include <string_view>

#include "pre_fade_fmin_analysis.hpp"

namespace wuwa_tfr::clearview {

// 反虚化工作档位：
// - Off:          使用游戏原版管线（保持默认虚化）
// - FullSolid:    相机近距系数改写为 1.0，完全实体无虚化
// - SoftAntiClip: 相机近距系数改写为 0.5（精确 IEEE-754），约 78% 柔和透视以缓解极端贴脸穿模
enum class AntiFadeMode : std::uint8_t {
  Off = 0,
  FullSolid = 1,
  SoftAntiClip = 2,
};

inline constexpr AntiFadeMode SanitizeAntiFadeMode(int raw) noexcept {
  switch (raw) {
    case 0:
      return AntiFadeMode::Off;
    case 1:
      return AntiFadeMode::FullSolid;
    case 2:
      return AntiFadeMode::SoftAntiClip;
    default:
      return AntiFadeMode::FullSolid;
  }
}

inline constexpr AntiFadeMode NextAntiFadeMode(
    AntiFadeMode current, bool soft_mode_enabled) noexcept {
  switch (current) {
    case AntiFadeMode::Off:
      return AntiFadeMode::FullSolid;
    case AntiFadeMode::FullSolid:
      return soft_mode_enabled ? AntiFadeMode::SoftAntiClip : AntiFadeMode::Off;
    case AntiFadeMode::SoftAntiClip:
      return AntiFadeMode::Off;
  }
  return AntiFadeMode::FullSolid;
}

inline constexpr std::string_view RewriteLiteralForMode(
    AntiFadeMode mode) noexcept {
  switch (mode) {
    case AntiFadeMode::FullSolid:
      return kPreFadeRewriteLiteral;       // "1.000000e+00"
    case AntiFadeMode::SoftAntiClip:
      return kPreFadeSoftRewriteLiteral;   // "5.000000e-01"
    case AntiFadeMode::Off:
    default:
      return {};
  }
}

inline constexpr const char* AntiFadeModeLabelEn(AntiFadeMode mode) noexcept {
  switch (mode) {
    case AntiFadeMode::Off:
      return "Original (Off)";
    case AntiFadeMode::FullSolid:
      return "Full Solid (1.0)";
    case AntiFadeMode::SoftAntiClip:
      return "Soft Anti-Clip (0.5)";
  }
  return "Unknown";
}

inline constexpr const char* AntiFadeModeLabelCn(AntiFadeMode mode) noexcept {
  switch (mode) {
    case AntiFadeMode::Off:
      return "关闭 (原版虚化)";
    case AntiFadeMode::FullSolid:
      return "完全实心 (1.0)";
    case AntiFadeMode::SoftAntiClip:
      return "柔和防穿模 (0.5)";
  }
  return "未知";
}

}  // namespace wuwa_tfr::clearview
