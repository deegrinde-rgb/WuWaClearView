// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView

#include "clearview/fade_mode.hpp"
#include "clearview/hotkey_controller.hpp"
#include "test_check.hpp"

using namespace wuwa_tfr::clearview;

int main() {
  HotkeyAndPhotoController ctrl;

  // 1. 非前台窗口时绝不触发快捷键
  CHECK(ctrl.PollEdges(false, true, false, false, false) == HotkeyAction::None);

  // 2. 上升沿触发一次，持续按住不重复触发，松开后再按触发第二次
  CHECK(ctrl.PollEdges(true, true, false, false, false) ==
        HotkeyAction::TogglePhotoMode);
  CHECK(ctrl.PollEdges(true, true, false, false, false) == HotkeyAction::None);
  CHECK(ctrl.PollEdges(true, false, false, false, false) == HotkeyAction::None);
  CHECK(ctrl.PollEdges(true, false, true, false, false) ==
        HotkeyAction::CycleAntiFadeMode);

  // 3. 鉴赏/拍照模式开关记忆与恢复
  const FeatureSwitchState daily{AntiFadeMode::SoftAntiClip, false, false};
  const FeatureSwitchState photo_on = ctrl.TogglePhotoMode(daily);
  CHECK(ctrl.photo_mode_active());
  CHECK(photo_on.antifade_mode == AntiFadeMode::FullSolid);
  CHECK(photo_on.hide_uid);
  CHECK(photo_on.hide_underwater);

  const FeatureSwitchState restored = ctrl.TogglePhotoMode(photo_on);
  CHECK(!ctrl.photo_mode_active());
  CHECK(restored.antifade_mode == AntiFadeMode::SoftAntiClip);
  CHECK(!restored.hide_uid);
  CHECK(!restored.hide_underwater);

  // 4. 反虚化三档循环测试
  CHECK(NextAntiFadeMode(AntiFadeMode::Off, true) == AntiFadeMode::FullSolid);
  CHECK(NextAntiFadeMode(AntiFadeMode::FullSolid, true) ==
        AntiFadeMode::SoftAntiClip);
  CHECK(NextAntiFadeMode(AntiFadeMode::SoftAntiClip, true) ==
        AntiFadeMode::Off);
  CHECK(NextAntiFadeMode(AntiFadeMode::FullSolid, false) == AntiFadeMode::Off);

  // 5. Toast 生命周期测试
  ctrl.ShowToast("Test Toast", 1000, 1800);
  const auto active_toast = ctrl.CurrentToast(1500);
  CHECK(active_toast.visible);
  CHECK(active_toast.text == "Test Toast");
  CHECK(active_toast.remaining_seconds > 1.2f);
  CHECK(!ctrl.CurrentToast(2800).visible);

  // 6. 虚拟键名格式化
  CHECK(FormatVirtualKeyName(0x77) == "F8");
  CHECK(FormatVirtualKeyName(0x78) == "F9");
  CHECK(FormatVirtualKeyName(0) == "Disabled");

  return 0;
}
