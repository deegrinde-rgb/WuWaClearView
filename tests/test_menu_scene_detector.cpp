// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView

#include "clearview/menu_scene_detector.hpp"
#include "test_check.hpp"

using namespace wuwa_tfr;
using namespace wuwa_tfr::clearview;

namespace {

// 基于真实 2560x1600 (16:10) 屏幕比例构造 LGUI 文本包围盒：
// half_w = 1280, half_h = 800
UidDrawCandidateMetrics MakeBox2560x1600(
    float nx0, float nx1, float ny0, float ny1, std::uint32_t indices) {
  UidDrawCandidateMetrics m;
  m.rt_width = 2560;
  m.rt_height = 1600;
  m.vp_width = 2560.0f;
  m.vp_height = 1600.0f;
  m.instance_count = 1;
  m.index_count = indices;
  m.min_x = nx0 * 1280.0f;
  m.max_x = nx1 * 1280.0f;
  m.min_y = ny0 * 800.0f;
  m.max_y = ny1 * 800.0f;
  m.min_z = 0.0f;
  m.max_z = 0.0f;
  return m;
}

}  // namespace

int main() {
  // 1. 区域分类测试
  // 武器/强化页左上角大标题（2字 = 12 索引）
  const auto header = ClassifyUiTextRegion(
      MakeBox2560x1600(-0.89f, -0.80f, 0.86f, 0.93f, 12));
  CHECK(header.valid);
  CHECK(header.kind == UiTextRegionKind::TopLeftMenuHeader);

  // 强化页右上角贝币数字 "12099021"（8字 = 48 索引）
  const auto currency = ClassifyUiTextRegion(
      MakeBox2560x1600(0.50f, 0.70f, 0.87f, 0.92f, 48));
  CHECK(currency.valid);
  CHECK(currency.kind == UiTextRegionKind::TopRightCurrencyBar);

  // 大世界底部血条数字 "41000/41000"（11字 = 66 索引）
  const auto hp_hud = ClassifyUiTextRegion(
      MakeBox2560x1600(-0.12f, 0.12f, -0.92f, -0.87f, 66));
  CHECK(hp_hud.valid);
  CHECK(hp_hud.kind == UiTextRegionKind::BottomCenterGameplayHud);

  // 大世界右上角网络延迟 "70ms"（4字 = 24 索引）
  const auto ping = ClassifyUiTextRegion(
      MakeBox2560x1600(0.90f, 0.97f, 0.80f, 0.84f, 24));
  CHECK(ping.valid);
  CHECK(ping.kind == UiTextRegionKind::TopRightPingText);

  // 2. 完整场景转换状态机测试
  MenuSceneTracker tracker;

  // 大世界正常游玩帧：含血条 + Ping + 右下角 UID -> 不应暂停反虚化
  tracker.ObserveDraw(MakeBox2560x1600(-0.12f, 0.12f, -0.92f, -0.87f, 66));
  tracker.ObserveDraw(MakeBox2560x1600(0.90f, 0.97f, 0.80f, 0.84f, 24));
  tracker.ObserveDraw(MakeBox2560x1600(0.76f, 0.98f, -0.98f, -0.93f, 96));
  CHECK(!tracker.OnPresent());

  // 打开角色-武器页面：左上角出现「武器」标题，底部无血条 -> 立即暂停反虚化
  tracker.ObserveDraw(MakeBox2560x1600(-0.89f, -0.80f, 0.86f, 0.93f, 12));
  tracker.ObserveDraw(MakeBox2560x1600(0.76f, 0.98f, -0.98f, -0.93f, 96));
  CHECK(tracker.OnPresent());

  // 点击「培养」切页时的 2 帧黑屏/空白过渡帧 -> 滞后保持暂停，防止角色闪现挡镜头
  CHECK(tracker.OnPresent());
  CHECK(tracker.OnPresent());

  // 进入武器强化/培养页面：左上角「强化」+ 右上角贝币「12099021」 -> 持续保持暂停
  tracker.ObserveDraw(MakeBox2560x1600(-0.89f, -0.80f, 0.86f, 0.93f, 12));
  tracker.ObserveDraw(MakeBox2560x1600(0.50f, 0.70f, 0.87f, 0.92f, 48));
  CHECK(tracker.OnPresent());

  // 退出菜单回到大世界：连续 2 帧确认出现血条 HUD 后立刻恢复反虚化
  tracker.ObserveDraw(MakeBox2560x1600(-0.12f, 0.12f, -0.92f, -0.87f, 66));
  CHECK(tracker.OnPresent());  // 第 1 帧防抖确认中
  tracker.ObserveDraw(MakeBox2560x1600(-0.12f, 0.12f, -0.92f, -0.87f, 66));
  CHECK(!tracker.OnPresent()); // 第 2 帧正式恢复大世界反虚化

  // 大世界隐藏全部 UI 拍照模式（0 个 UI 文本） -> 保持反虚化开启，不误暂停
  CHECK(!tracker.OnPresent());
  CHECK(!tracker.OnPresent());

  return 0;
}
