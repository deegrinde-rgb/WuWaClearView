// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView

#pragma once

#include <array>
#include <cstddef>
#include <cstdint>

#include "uid_hide_matcher.hpp"

namespace wuwa_tfr::clearview {

// 归一化屏幕坐标下的单个 LGUI UI 文本绘制区域分类
enum class UiTextRegionKind : std::uint8_t {
  Other = 0,
  TopLeftMenuHeader,        // 角色/武器/强化/声骸等全屏菜单左上角页面主标题
  TopRightCurrencyBar,      // 强化/商店等界面顶栏右侧货币/贝币数字
  LeftMenuPanelText,        // 角色/武器/强化界面左侧大块属性与详情文本
  BottomCenterGameplayHud,  // 大世界底部中央血条数字 / 等级 HUD
  TopRightPingText,         // 大世界右上角网络延迟 (xxms)
};

struct NormalizedUiTextBox {
  bool valid = false;
  float min_nx = 0.0f;
  float max_nx = 0.0f;
  float min_ny = 0.0f;
  float max_ny = 0.0f;
  std::uint32_t index_count = 0;
  UiTextRegionKind kind = UiTextRegionKind::Other;
};

// 将 UI 文本包围盒归一化到 [-1, +1] 屏幕坐标系并分类区域
NormalizedUiTextBox ClassifyUiTextRegion(
    const UidDrawCandidateMetrics& metrics) noexcept;

struct MenuFrameSignals {
  bool has_top_left_header = false;
  bool has_top_right_currency = false;
  bool has_bottom_center_hud = false;
  bool has_top_right_ping = false;
  std::uint32_t left_menu_panel_draws = 0;
  std::uint32_t total_ui_text_draws = 0;

  void Reset() noexcept {
    has_top_left_header = false;
    has_top_right_currency = false;
    has_bottom_center_hud = false;
    has_top_right_ping = false;
    left_menu_panel_draws = 0;
    total_ui_text_draws = 0;
  }

  void Observe(const NormalizedUiTextBox& box) noexcept {
    if (!box.valid) return;
    ++total_ui_text_draws;
    switch (box.kind) {
      case UiTextRegionKind::TopLeftMenuHeader:
        has_top_left_header = true;
        break;
      case UiTextRegionKind::TopRightCurrencyBar:
        has_top_right_currency = true;
        break;
      case UiTextRegionKind::LeftMenuPanelText:
        ++left_menu_panel_draws;
        break;
      case UiTextRegionKind::BottomCenterGameplayHud:
        has_bottom_center_hud = true;
        break;
      case UiTextRegionKind::TopRightPingText:
        has_top_right_ping = true;
        break;
      case UiTextRegionKind::Other:
        break;
    }
  }
};

struct MenuDetectorTelemetrySnapshot {
  bool enabled = true;
  bool menu_suspended = false;
  std::uint64_t suspend_transitions = 0;
  MenuFrameSignals last_frame{};
  std::size_t sample_count = 0;
  std::array<NormalizedUiTextBox, 8> recent_samples{};
};

// 带防抖滞后的菜单场景追踪器：
// 在角色/武器/强化/声骸等全屏养成界面自动暂停反虚化（切回游戏原版 PSO），
// 退出回到大世界或拍照隐藏 UI 时自动恢复反虚化。
class MenuSceneTracker {
 public:
  static constexpr std::uint32_t kSuspendHoldFrames = 8;
  static constexpr std::uint32_t kGameplayConfirmFrames = 2;

  void Reset() noexcept {
    current_frame_.Reset();
    last_frame_.Reset();
    sample_count_ = 0;
    suspended_ = false;
    hold_frames_remaining_ = 0;
    gameplay_confirm_streak_ = 0;
  }

  void ObserveDraw(const UidDrawCandidateMetrics& metrics) noexcept {
    const NormalizedUiTextBox box = ClassifyUiTextRegion(metrics);
    if (!box.valid) return;
    current_frame_.Observe(box);
    if (sample_count_ < current_samples_.size()) {
      current_samples_[sample_count_++] = box;
    }
  }

  // 每帧 Present 时结算当前帧信号，返回是否应暂停反虚化
  bool OnPresent() noexcept;

  bool suspended() const noexcept { return suspended_; }

  MenuDetectorTelemetrySnapshot snapshot(bool enabled) const noexcept {
    MenuDetectorTelemetrySnapshot out;
    out.enabled = enabled;
    out.menu_suspended = enabled && suspended_;
    out.suspend_transitions = suspend_transitions_;
    out.last_frame = last_frame_;
    out.sample_count = last_sample_count_;
    out.recent_samples = last_samples_;
    return out;
  }

 private:
  MenuFrameSignals current_frame_{};
  MenuFrameSignals last_frame_{};
  std::array<NormalizedUiTextBox, 8> current_samples_{};
  std::size_t sample_count_ = 0;
  std::array<NormalizedUiTextBox, 8> last_samples_{};
  std::size_t last_sample_count_ = 0;

  bool suspended_ = false;
  std::uint32_t hold_frames_remaining_ = 0;
  std::uint32_t gameplay_confirm_streak_ = 0;
  std::uint64_t suspend_transitions_ = 0;
};

}  // namespace wuwa_tfr::clearview
