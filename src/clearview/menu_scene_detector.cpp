// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView

#include "clearview/menu_scene_detector.hpp"

#include <algorithm>
#include <cmath>

namespace wuwa_tfr::clearview {

NormalizedUiTextBox ClassifyUiTextRegion(
    const UidDrawCandidateMetrics& m) noexcept {
  NormalizedUiTextBox out;
  if (m.rt_width < 640 || m.rt_height < 360) return out;
  if (!std::isfinite(m.vp_width) || !std::isfinite(m.vp_height) ||
      m.vp_width < 640.0f || m.vp_height < 240.0f)
    return out;
  if (m.instance_count != 1) return out;
  constexpr std::uint32_t kMaxUiTextIndexCount = 600;
  if (m.index_count < 6 || m.index_count > kMaxUiTextIndexCount ||
      (m.index_count % 6) != 0)
    return out;

  if (!std::isfinite(m.min_x) || !std::isfinite(m.max_x) ||
      !std::isfinite(m.min_y) || !std::isfinite(m.max_y) ||
      !std::isfinite(m.min_z) || !std::isfinite(m.max_z))
    return out;
  if (m.min_x >= m.max_x || m.min_y >= m.max_y) return out;
  if (std::fabs(m.min_z) > 1.0f || std::fabs(m.max_z) > 1.0f) return out;

  // 与 uid_hide_matcher.cpp 保持完全一致的 LGUI 屏幕空间归一化坐标换算
  constexpr float kRefAspect = 16.0f / 9.0f;
  const float scale = std::min(static_cast<float>(m.rt_width) / 16.0f,
      static_cast<float>(m.rt_height) / 9.0f);
  const float ref_half_w = scale * 8.0f;
  const float ref_half_h = scale * 4.5f;
  const float vp_aspect = m.vp_width / m.vp_height;

  float half_w = 0.0f;
  float half_h = 0.0f;
  if (vp_aspect >= kRefAspect) {
    half_h = ref_half_h;
    half_w = ref_half_h * vp_aspect;
  } else {
    half_w = ref_half_w;
    half_h = ref_half_w / vp_aspect;
  }

  out.valid = true;
  out.min_nx = m.min_x / half_w;
  out.max_nx = m.max_x / half_w;
  out.min_ny = m.min_y / half_h;
  out.max_ny = m.max_y / half_h;
  out.index_count = m.index_count;

  const float width_nx = out.max_nx - out.min_nx;
  const float height_ny = out.max_ny - out.min_ny;

  // 1. 全屏菜单左上角页面主标题（「武器」「强化」「角色」「声骸」/ "Weapon" / "Enhance"）
  //    大世界左上角为小地图圆弧，ny >= 0.78 区域无任何文本
  if (m.index_count >= 12 && m.index_count <= 360 &&
      out.min_nx >= -0.96f && out.min_nx <= -0.70f && out.max_nx <= -0.30f &&
      out.min_ny >= 0.78f && out.max_ny <= 0.99f &&
      height_ny >= 0.018f && height_ny <= 0.13f &&
      width_nx >= 0.020f && width_nx <= 0.60f) {
    out.kind = UiTextRegionKind::TopLeftMenuHeader;
    return out;
  }

  // 2. 强化/培养/商店界面顶栏右侧货币数字（例如贝币余额 12099021）
  //    大世界该区域为纯图标按钮，无文本
  if (m.index_count >= 6 && m.index_count <= 240 &&
      out.min_nx >= 0.22f && out.max_nx <= 0.85f &&
      out.min_ny >= 0.80f && out.max_ny <= 0.99f &&
      height_ny >= 0.015f && height_ny <= 0.095f &&
      width_nx >= 0.015f && width_nx <= 0.50f) {
    out.kind = UiTextRegionKind::TopRightCurrencyBar;
    return out;
  }

  // 3. 大世界底部中央血条 / 等级 HUD（如 "16819/16819"、"Lv.90"）
  if (m.index_count >= 12 && m.index_count <= 240 &&
      out.min_nx >= -0.32f && out.max_nx <= 0.36f &&
      out.min_ny >= -0.96f && out.max_ny <= -0.74f &&
      height_ny >= 0.010f && height_ny <= 0.075f &&
      width_nx >= 0.020f && width_nx <= 0.50f) {
    out.kind = UiTextRegionKind::BottomCenterGameplayHud;
    return out;
  }

  // 4. 大世界右上角网络延迟文本（如 "50ms" / "65ms" / "70ms"）
  if (m.index_count >= 18 && m.index_count <= 120 &&
      out.min_nx >= 0.84f && out.max_nx <= 1.01f &&
      out.min_ny >= 0.72f && out.max_ny <= 0.90f &&
      height_ny >= 0.009f && height_ny <= 0.055f &&
      width_nx >= 0.015f && width_nx <= 0.16f) {
    out.kind = UiTextRegionKind::TopRightPingText;
    return out;
  }

  // 5. 角色/武器/强化界面左侧详情面板文字块（武器名称、攻击/暴击数值、强化按钮等）
  if (m.index_count >= 12 && m.index_count <= 600 &&
      out.min_nx >= -0.92f && out.max_nx <= -0.20f &&
      out.min_ny >= -0.88f && out.max_ny <= 0.78f &&
      height_ny >= 0.012f && height_ny <= 0.45f) {
    out.kind = UiTextRegionKind::LeftMenuPanelText;
    return out;
  }

  out.kind = UiTextRegionKind::Other;
  return out;
}

bool MenuSceneTracker::OnPresent() noexcept {
  const MenuFrameSignals frame = current_frame_;
  last_frame_ = frame;
  last_samples_ = current_samples_;
  last_sample_count_ = sample_count_;

  current_frame_.Reset();
  sample_count_ = 0;

  const bool gameplay_hud_present =
      frame.has_bottom_center_hud || frame.has_top_right_ping;
  const bool explicit_menu_present =
      frame.has_top_left_header || frame.has_top_right_currency;
  const bool dense_left_panel_without_hud =
      !gameplay_hud_present && frame.left_menu_panel_draws >= 3;

  const bool is_menu_frame =
      (explicit_menu_present && !gameplay_hud_present) ||
      dense_left_panel_without_hud;

  const bool was_suspended = suspended_;
  if (is_menu_frame) {
    suspended_ = true;
    hold_frames_remaining_ = kSuspendHoldFrames;
    gameplay_confirm_streak_ = 0;
  } else if (gameplay_hud_present) {
    ++gameplay_confirm_streak_;
    if (gameplay_confirm_streak_ >= kGameplayConfirmFrames) {
      suspended_ = false;
      hold_frames_remaining_ = 0;
    }
  } else {
    // 过渡黑屏或隐藏 UI 拍照模式：仅在 hold 计数器耗尽后平滑恢复
    gameplay_confirm_streak_ = 0;
    if (hold_frames_remaining_ > 0) {
      --hold_frames_remaining_;
    }
    if (hold_frames_remaining_ == 0) {
      suspended_ = false;
    }
  }

  if (!was_suspended && suspended_) {
    ++suspend_transitions_;
  }
  return suspended_;
}

}  // namespace wuwa_tfr::clearview
