// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView (derived from WuwaTFR)

#include "addon_variant.hpp"

#include <Windows.h>
#include <Psapi.h>
#include <imgui.h>
#include <reshade.hpp>

#include <atomic>
#include <chrono>
#include <fstream>
#include <mutex>
#include <sstream>
#include <string>
#include <string_view>

#include "addon_shared.hpp"
#include "clearview/clearview_fade_runtime.hpp"
#include "clearview/fade_mode.hpp"
#include "clearview/hotkey_controller.hpp"
#include "internal_pipeline_event.hpp"
#include "memory_telemetry.hpp"
#include "uid_hide_runtime.hpp"
#include "underwater_distortion_runtime.hpp"

using namespace reshade::api;
using namespace wuwa_tfr::clearview;

extern "C" __declspec(dllexport) const char* NAME = "WuWaClearView";
extern "C" __declspec(dllexport) const char* DESCRIPTION =
    "Enhanced DX12 camera-proximity anti-fade tool for Wuthering Waves "
    "(Disk Cache, Multi-Tier Opacity, Photo Mode Hotkeys & Live Diagnostics).";

namespace wuwa_tfr::variant {

namespace {

ClearViewFadeRuntime g_fade_runtime;
UidHideRuntime g_uid_hide_runtime;
UnderwaterDistortionRuntime g_underwater_runtime;
MemoryTelemetryController g_memory_telemetry;

std::mutex g_ui_state_mutex;
HotkeyAndPhotoController g_hotkey_controller;
std::atomic<bool> g_hotkeys_enabled{true};
std::atomic<bool> g_toast_enabled{true};
std::atomic<bool> g_chinese_ui{false};
std::filesystem::path g_cache_dir;
std::string g_last_action_status;

std::uint64_t SteadyNowMs() noexcept {
  return static_cast<std::uint64_t>(
      std::chrono::duration_cast<std::chrono::milliseconds>(
          std::chrono::steady_clock::now().time_since_epoch())
          .count());
}

bool IsCurrentProcessForeground() noexcept {
  const HWND fg = GetForegroundWindow();
  if (!fg) return false;
  DWORD fg_pid = 0;
  GetWindowThreadProcessId(fg, &fg_pid);
  return fg_pid == GetCurrentProcessId();
}

bool IsVkPressed(int vk) noexcept {
  if (vk <= 0) return false;
  return (GetAsyncKeyState(vk) & 0x8000) != 0;
}

FeatureSwitchState CurrentFeatureState() noexcept {
  return {
      g_fade_runtime.mode(),
      g_uid_hide_runtime.enabled(),
      g_underwater_runtime.enabled(),
  };
}

void ApplyFeatureState(const FeatureSwitchState& state, bool persist) {
  g_fade_runtime.set_mode(state.antifade_mode);
  g_uid_hide_runtime.set_enabled(state.hide_uid);
  g_underwater_runtime.set_enabled(state.hide_underwater);
  if (persist) {
    SaveConfigInt(L"General", L"AntiFadeMode",
        static_cast<int>(state.antifade_mode));
    SaveConfigFlag(L"General", L"HideUID", state.hide_uid);
    SaveConfigFlag(
        L"General", L"HideUnderwaterDistortion", state.hide_underwater);
  }
}

void PollGlobalHotkeys() {
  if (!g_hotkeys_enabled.load(std::memory_order_relaxed)) return;

  HotkeyBindings bindings;
  {
    std::lock_guard lock(g_ui_state_mutex);
    bindings = g_hotkey_controller.bindings();
  }

  const bool foreground = IsCurrentProcessForeground();
  const bool k_photo = foreground && IsVkPressed(bindings.photo_mode_vk);
  const bool k_fade = foreground && IsVkPressed(bindings.cycle_antifade_vk);
  const bool k_uid = foreground && IsVkPressed(bindings.toggle_uid_vk);
  const bool k_water = foreground && IsVkPressed(bindings.toggle_underwater_vk);

  HotkeyAction action = HotkeyAction::None;
  {
    std::lock_guard lock(g_ui_state_mutex);
    action = g_hotkey_controller.PollEdges(
        foreground, k_photo, k_fade, k_uid, k_water);
  }
  if (action == HotkeyAction::None) return;

  const bool cn = g_chinese_ui.load(std::memory_order_relaxed);
  const std::uint64_t now_ms = SteadyNowMs();
  std::string toast_msg;
  switch (action) {
    case HotkeyAction::TogglePhotoMode: {
      FeatureSwitchState next_state;
      bool now_active = false;
      {
        std::lock_guard lock(g_ui_state_mutex);
        next_state = g_hotkey_controller.TogglePhotoMode(CurrentFeatureState());
        now_active = g_hotkey_controller.photo_mode_active();
      }
      ApplyFeatureState(next_state, false);
      if (cn) {
        toast_msg = now_active
            ? "鉴赏/拍照模式：已开启 (完全实心 + 隐藏UID + 去水下马赛克)"
            : "鉴赏/拍照模式：已退出 (已恢复原有设置)";
      } else {
        toast_msg = now_active
            ? "Photo Mode: ON (Solid + Hide UID + No Underwater)"
            : "Photo Mode: OFF (Restored Previous Settings)";
      }
      break;
    }
    case HotkeyAction::CycleAntiFadeMode: {
      const AntiFadeMode next_mode = NextAntiFadeMode(
          g_fade_runtime.mode(), g_fade_runtime.soft_mode_enabled());
      g_fade_runtime.set_mode(next_mode);
      SaveConfigInt(
          L"General", L"AntiFadeMode", static_cast<int>(next_mode));
      {
        std::lock_guard lock(g_ui_state_mutex);
        g_hotkey_controller.ClearPhotoModeOverride();
      }
      toast_msg = cn
          ? (std::string("反虚化档位：") + AntiFadeModeLabelCn(next_mode))
          : (std::string("Anti-Fade: ") + AntiFadeModeLabelEn(next_mode));
      break;
    }
    case HotkeyAction::ToggleUidHide: {
      const bool next = !g_uid_hide_runtime.enabled();
      g_uid_hide_runtime.set_enabled(next);
      SaveConfigFlag(L"General", L"HideUID", next);
      {
        std::lock_guard lock(g_ui_state_mutex);
        g_hotkey_controller.ClearPhotoModeOverride();
      }
      toast_msg = cn
          ? (next ? "隐藏右下角 UID：已开启" : "隐藏右下角 UID：已关闭")
          : (next ? "Hide UID: ON" : "Hide UID: OFF");
      break;
    }
    case HotkeyAction::ToggleUnderwaterDistortion: {
      const bool next = !g_underwater_runtime.enabled();
      g_underwater_runtime.set_enabled(next);
      SaveConfigFlag(L"General", L"HideUnderwaterDistortion", next);
      {
        std::lock_guard lock(g_ui_state_mutex);
        g_hotkey_controller.ClearPhotoModeOverride();
      }
      toast_msg = cn
          ? (next ? "去水下马赛克：已开启" : "去水下马赛克：已关闭")
          : (next ? "Underwater Mosaic Removal: ON"
                  : "Underwater Mosaic Removal: OFF");
      break;
    }
    case HotkeyAction::None:
      break;
  }

  if (!toast_msg.empty()) {
    Log(reshade::log::level::info, "hotkey: " + toast_msg);
    if (g_toast_enabled.load(std::memory_order_relaxed)) {
      std::lock_guard lock(g_ui_state_mutex);
      g_hotkey_controller.ShowToast("WuWaClearView | " + toast_msg, now_ms);
    }
  }
}

std::string BuildDiagnosticReportText() {
  const auto fade = g_fade_runtime.health_snapshot();
  const auto uid = g_uid_hide_runtime.telemetry_snapshot();
  const auto menu = g_uid_hide_runtime.menu_telemetry_snapshot();
  const auto water = g_underwater_runtime.telemetry_snapshot();
  const double disk_total =
      static_cast<double>(fade.disk_cache.disk_hits + fade.disk_cache.disk_misses);
  const double hit_rate = disk_total > 0.0
      ? (static_cast<double>(fade.disk_cache.disk_hits) * 100.0 / disk_total)
      : 0.0;

  std::ostringstream oss;
  oss << "=== WuWaClearView Diagnostic Report ===\n"
      << "Version: " WUWA_CLEARVIEW_VERSION " (" WUWA_CLEARVIEW_BUILD_COMMIT ")\n"
      << "Active DX12 Devices: " << fade.active_devices << "\n"
      << "Current AntiFade Mode: " << AntiFadeModeLabelEn(g_fade_runtime.mode()) << "\n"
      << "Soft Mode Enabled: " << (g_fade_runtime.soft_mode_enabled() ? "Yes" : "No") << "\n"
      << "Auto-Suspend in Menus: " << (menu.enabled ? "Yes" : "No")
      << " (Current=" << (menu.menu_suspended ? "SUSPENDED" : "ACTIVE")
      << ", Transitions=" << menu.suspend_transitions << ")\n"
      << "Preserve Zero-Hide (Shader): "
      << (g_fade_runtime.preserve_zero_hide() ? "Yes" : "No") << "\n"
      << "Menu Frame Signals: header=" << (menu.last_frame.has_top_left_header ? 1 : 0)
      << " currency=" << (menu.last_frame.has_top_right_currency ? 1 : 0)
      << " left_panel=" << menu.last_frame.left_menu_panel_draws
      << " bottom_hud=" << (menu.last_frame.has_bottom_center_hud ? 1 : 0)
      << " ping=" << (menu.last_frame.has_top_right_ping ? 1 : 0)
      << " total_ui_text=" << menu.last_frame.total_ui_text_draws << "\n";
  for (std::size_t i = 0; i < menu.sample_count; ++i) {
    const auto& s = menu.recent_samples[i];
    oss << "  UI Sample[" << i << "]: kind=" << static_cast<int>(s.kind)
        << " idx=" << s.index_count
        << " nx=[" << s.min_nx << "," << s.max_nx << "]"
        << " ny=[" << s.min_ny << "," << s.max_ny << "]\n";
  }
  oss << "Scanned DXIL Pixel Shaders: " << fade.scanned_pixel_shaders << "\n"
      << "Matched Transparency Filter Shaders: " << fade.matched_shaders_total << "\n"
      << "Prepared Solid (1.0) Shaders: " << fade.prepared_solid_total << "\n"
      << "Prepared Soft (0.5) Shaders: " << fade.prepared_soft_total << "\n"
      << "Live Solid PSOs: " << fade.live_solid_pipelines << "\n"
      << "Live Soft PSOs: " << fade.live_soft_pipelines << "\n"
      << "Total Replacement PSOs Created: " << fade.replacements_created_total << "\n"
      << "Genuine Failures: " << fade.replacements_failed_total << "\n"
      << "Replacement Binds: " << fade.replacement_binds_total << "\n"
      << "Memory Cache Entries: " << fade.shader_cache_entries
      << " (" << fade.shader_cache_bytecode_bytes << " bytes)\n"
      << "Disk Cache Enabled: " << (fade.disk_cache.enabled ? "Yes" : "No") << "\n"
      << "Disk Cache Hits/Misses: " << fade.disk_cache.disk_hits << "/"
      << fade.disk_cache.disk_misses << " (" << static_cast<int>(hit_rate) << "%)\n"
      << "Disk Cache Writes / CorruptOrStale: " << fade.disk_cache.disk_writes
      << " / " << fade.disk_cache.disk_corrupt_or_stale << "\n"
      << "UID Candidate PSOs / Skipped Draws: " << uid.candidate_psos << " / "
      << uid.skipped_draws_total << "\n"
      << "Underwater Candidate PSOs / Armed / Skipped: " << water.candidate_psos
      << " / " << water.armed_groups << " / " << water.skipped_draws_total << "\n";
  return oss.str();
}

void ExportDiagnosticReport() {
  const std::string report = BuildDiagnosticReportText();
  Log(reshade::log::level::info, "\n" + report);

  std::filesystem::path report_dir = g_cache_dir.empty()
      ? g_addon_directory
      : g_cache_dir.parent_path();
  std::error_code ec;
  if (!report_dir.empty()) {
    std::filesystem::create_directories(report_dir, ec);
    const auto out_path = report_dir / L"diagnostic_report.txt";
    std::ofstream out(out_path, std::ios::binary | std::ios::trunc);
    if (out.is_open()) {
      out.write(report.data(), static_cast<std::streamsize>(report.size()));
      out.close();
      std::lock_guard lock(g_ui_state_mutex);
      g_last_action_status = "Saved report to: " + out_path.string();
      return;
    }
  }
  std::lock_guard lock(g_ui_state_mutex);
  g_last_action_status = "Written report to ReShade.log";
}

void OnInitPublicDevice(device* owner) {
  if (g_target_process) g_fade_runtime.OnInitDevice(owner);
}

void OnDestroyPublicDevice(device* owner) {
  if (!g_target_process) return;
  g_fade_runtime.OnDestroyDevice(owner);
  g_uid_hide_runtime.OnDestroyDevice(owner);
  g_underwater_runtime.OnDestroyDevice(owner);
}

void OnInitPublicPipeline(device* owner, pipeline_layout layout,
    std::uint32_t count, const pipeline_subobject* subobjects,
    pipeline application_pipeline) {
  if (!g_target_process || IsInternalPipelineEvent()) return;
  g_fade_runtime.OnInitPipeline(
      owner, layout, count, subobjects, application_pipeline);
  g_uid_hide_runtime.OnInitPipeline(
      owner, layout, count, subobjects, application_pipeline);
  g_underwater_runtime.OnInitPipeline(
      owner, layout, count, subobjects, application_pipeline);
}

void OnDestroyPublicPipeline(device* owner, pipeline application_pipeline) {
  if (!g_target_process || IsInternalPipelineEvent()) return;
  g_fade_runtime.OnDestroyPipeline(owner, application_pipeline);
  g_uid_hide_runtime.OnDestroyPipeline(owner, application_pipeline);
  g_underwater_runtime.OnDestroyPipeline(owner, application_pipeline);
}

void OnBindPublicPipeline(command_list* list, pipeline_stage stages,
    pipeline application_pipeline) {
  if (!g_target_process || IsInternalPipelineEvent()) return;
  g_fade_runtime.OnBindPipeline(list, stages, application_pipeline);
  g_uid_hide_runtime.OnBindPipeline(list, stages, application_pipeline);
  g_underwater_runtime.OnBindPipeline(list, stages, application_pipeline);
}

void OnInitPublicCommandList(command_list* list) {
  if (!g_target_process) return;
  g_uid_hide_runtime.OnInitCommandList(list);
  g_underwater_runtime.OnInitCommandList(list);
}

void OnDestroyPublicCommandList(command_list* list) {
  if (!g_target_process) return;
  g_uid_hide_runtime.OnDestroyCommandList(list);
  g_underwater_runtime.OnDestroyCommandList(list);
}

void OnResetPublicCommandList(command_list* list) {
  if (!g_target_process) return;
  g_uid_hide_runtime.OnResetCommandList(list);
  g_underwater_runtime.OnResetCommandList(list);
}

void OnBindPublicRenderTargets(command_list* list, std::uint32_t count,
    const resource_view* rtvs, resource_view dsv) {
  if (!g_target_process) return;
  g_uid_hide_runtime.OnBindRenderTargets(list, count, rtvs, dsv);
  g_underwater_runtime.OnBindRenderTargets(list, count, rtvs, dsv);
}

bool OnBeginPublicRenderPass(command_list* list, std::uint32_t count,
    const render_pass_render_target_desc* rts,
    const render_pass_depth_stencil_desc* ds, render_pass_flags flags) {
  if (!g_target_process) return false;
  const bool uid_skip =
      g_uid_hide_runtime.OnBeginRenderPass(list, count, rts, ds, flags);
  const bool underwater_skip =
      g_underwater_runtime.OnBeginRenderPass(list, count, rts, ds, flags);
  return uid_skip || underwater_skip;
}

bool OnEndPublicRenderPass(command_list* list) {
  if (!g_target_process) return false;
  const bool uid_skip = g_uid_hide_runtime.OnEndRenderPass(list);
  const bool underwater_skip = g_underwater_runtime.OnEndRenderPass(list);
  return uid_skip || underwater_skip;
}

void OnBindPublicViewports(command_list* list, std::uint32_t first,
    std::uint32_t count, const viewport* viewports) {
  if (g_target_process)
    g_uid_hide_runtime.OnBindViewports(list, first, count, viewports);
}

void OnBindPublicVertexBuffers(command_list* list, std::uint32_t first,
    std::uint32_t count, const resource* buffers, const std::uint64_t* offsets,
    const std::uint32_t* strides) {
  if (!g_target_process) return;
  g_uid_hide_runtime.OnBindVertexBuffers(
      list, first, count, buffers, offsets, strides);
  g_underwater_runtime.OnBindVertexBuffers(
      list, first, count, buffers, offsets, strides);
}

void OnBindPublicIndexBuffer(command_list* list, resource buffer,
    std::uint64_t offset, std::uint32_t index_size) {
  if (!g_target_process) return;
  g_uid_hide_runtime.OnBindIndexBuffer(list, buffer, offset, index_size);
  g_underwater_runtime.OnBindIndexBuffer(list, buffer, offset, index_size);
}

bool OnPublicDrawIndexed(command_list* list, std::uint32_t index_count,
    std::uint32_t instance_count, std::uint32_t first_index,
    std::int32_t vertex_offset, std::uint32_t first_instance) {
  if (!g_target_process) return false;
  if (g_uid_hide_runtime.OnDrawIndexed(list, index_count, instance_count,
          first_index, vertex_offset, first_instance))
    return true;
  return g_underwater_runtime.OnDrawIndexed(list, index_count, instance_count,
      first_index, vertex_offset, first_instance);
}

void OnExecutePublicSecondaryCommandList(
    command_list* primary, command_list* secondary) {
  if (!g_target_process) return;
  g_uid_hide_runtime.OnExecuteBundle(primary);
  g_underwater_runtime.OnExecuteSecondaryCommandList(primary, secondary);
}

void OnExecutePublicCommandList(command_queue* queue, command_list* list) {
  if (g_target_process)
    g_underwater_runtime.OnExecuteCommandList(queue, list);
}

void OnPublicPresent(command_queue* queue, swapchain*, const rect*, const rect*,
    std::uint32_t, const rect*) noexcept {
  if (!g_target_process) return;
  try {
    g_uid_hide_runtime.OnPresent();
    g_fade_runtime.set_menu_suspended(g_uid_hide_runtime.menu_suspended());
    g_underwater_runtime.OnPresent(queue);
    PollGlobalHotkeys();
  } catch (...) {
  }
}

}  // namespace

void InitializeVariant() {
  g_fade_runtime.set_dxc_runtime_directory(g_addon_directory);

  const bool preserve_zero_hide =
      ConfigFlag(L"General", L"PreserveZeroHide", false);
  g_fade_runtime.set_preserve_zero_hide(preserve_zero_hide);

  const bool disk_cache_enabled =
      ConfigFlag(L"Cache", L"EnableDiskCache", true);
  g_cache_dir = ConfigPathValue(
      L"Cache", L"CacheDirectory", L"%LOCALAPPDATA%\\WuWaClearView\\cache");
  g_fade_runtime.configure_disk_cache(g_cache_dir, disk_cache_enabled);

  const bool soft_enabled = ConfigFlag(L"General", L"EnableSoftMode", true);
  g_fade_runtime.set_soft_mode_enabled(soft_enabled);

  const AntiFadeMode initial_mode = SanitizeAntiFadeMode(
      ConfigInt(L"General", L"AntiFadeMode", 1));
  g_fade_runtime.set_mode(initial_mode);
  g_uid_hide_runtime.set_enabled(ConfigFlag(L"General", L"HideUID", false));
  g_uid_hide_runtime.set_menu_detector_enabled(
      ConfigFlag(L"General", L"AutoMenuSuspend", true));
  g_underwater_runtime.set_enabled(
      ConfigFlag(L"General", L"HideUnderwaterDistortion", false));

  g_hotkeys_enabled.store(
      ConfigFlag(L"Hotkeys", L"EnableHotkeys", true), std::memory_order_relaxed);
  g_toast_enabled.store(
      ConfigFlag(L"UI", L"ShowToast", true), std::memory_order_relaxed);
  g_chinese_ui.store(
      ConfigFlag(L"UI", L"ChineseUI", false), std::memory_order_relaxed);

  HotkeyBindings bindings;
  bindings.photo_mode_vk = ConfigInt(L"Hotkeys", L"PhotoModeVK", 0x77);
  bindings.cycle_antifade_vk = ConfigInt(L"Hotkeys", L"CycleAntiFadeVK", 0x78);
  bindings.toggle_uid_vk = ConfigInt(L"Hotkeys", L"ToggleUidVK", 0x79);
  bindings.toggle_underwater_vk =
      ConfigInt(L"Hotkeys", L"ToggleUnderwaterVK", 0x76);
  {
    std::lock_guard lock(g_ui_state_mutex);
    g_hotkey_controller.set_bindings(bindings);
  }
}

void RegisterVariantEvents() {
  reshade::register_event<reshade::addon_event::init_device>(
      OnInitPublicDevice);
  reshade::register_event<reshade::addon_event::destroy_device>(
      OnDestroyPublicDevice);
  reshade::register_event<reshade::addon_event::init_pipeline>(
      OnInitPublicPipeline);
  reshade::register_event<reshade::addon_event::destroy_pipeline>(
      OnDestroyPublicPipeline);
  reshade::register_event<reshade::addon_event::bind_pipeline>(
      OnBindPublicPipeline);
  reshade::register_event<reshade::addon_event::init_command_list>(
      OnInitPublicCommandList);
  reshade::register_event<reshade::addon_event::destroy_command_list>(
      OnDestroyPublicCommandList);
  reshade::register_event<reshade::addon_event::reset_command_list>(
      OnResetPublicCommandList);
  reshade::register_event<
      reshade::addon_event::bind_render_targets_and_depth_stencil>(
      OnBindPublicRenderTargets);
  reshade::register_event<reshade::addon_event::begin_render_pass>(
      OnBeginPublicRenderPass);
  reshade::register_event<reshade::addon_event::end_render_pass>(
      OnEndPublicRenderPass);
  reshade::register_event<reshade::addon_event::bind_viewports>(
      OnBindPublicViewports);
  reshade::register_event<reshade::addon_event::bind_vertex_buffers>(
      OnBindPublicVertexBuffers);
  reshade::register_event<reshade::addon_event::bind_index_buffer>(
      OnBindPublicIndexBuffer);
  reshade::register_event<reshade::addon_event::draw_indexed>(
      OnPublicDrawIndexed);
  reshade::register_event<
      reshade::addon_event::execute_secondary_command_list>(
      OnExecutePublicSecondaryCommandList);
  reshade::register_event<reshade::addon_event::execute_command_list>(
      OnExecutePublicCommandList);
  reshade::register_event<reshade::addon_event::present>(OnPublicPresent);
}

void DrawToastOverlay(effect_runtime*) {
  if (!g_toast_enabled.load(std::memory_order_relaxed)) return;

  ToastMessage toast;
  {
    std::lock_guard lock(g_ui_state_mutex);
    toast = g_hotkey_controller.CurrentToast(SteadyNowMs());
  }
  if (!toast.visible || toast.text.empty()) return;

  const ImGuiIO& io = ImGui::GetIO();
  const ImVec2 pos(io.DisplaySize.x - 20.0f, 20.0f);
  ImGui::SetNextWindowPos(pos, ImGuiCond_Always, ImVec2(1.0f, 0.0f));
  const float alpha = toast.remaining_seconds < 0.35f
      ? (toast.remaining_seconds / 0.35f) * 0.85f
      : 0.85f;
  ImGui::SetNextWindowBgAlpha(alpha);
  constexpr ImGuiWindowFlags kFlags = ImGuiWindowFlags_NoDecoration |
      ImGuiWindowFlags_NoInputs | ImGuiWindowFlags_NoNav |
      ImGuiWindowFlags_AlwaysAutoResize | ImGuiWindowFlags_NoSavedSettings |
      ImGuiWindowFlags_NoFocusOnAppearing;
  if (ImGui::Begin("##WuWaClearViewToast", nullptr, kFlags)) {
    ImGui::TextUnformatted(toast.text.c_str());
  }
  ImGui::End();
}

void DrawVariantOverlay() {
  const bool cn = g_chinese_ui.load(std::memory_order_relaxed);
  const auto label = [cn](const char* en, const char* zh) {
    return cn ? zh : en;
  };

  // --- 核心功能开关 ---
  ImGui::Separator();
  ImGui::TextUnformatted(label("Core Anti-Fade Mode", "核心反虚化模式"));

  int mode_idx = static_cast<int>(g_fade_runtime.mode());
  const bool soft_enabled = g_fade_runtime.soft_mode_enabled();
  const char* modes_en[] = {
      "Original (Off)", "Full Solid (1.0)", "Soft Anti-Clip (0.5)"};
  const char* modes_zh[] = {
      "关闭 (原版虚化)", "完全实心 (1.0)", "柔和防穿模 (0.5)"};
  const int mode_count = soft_enabled ? 3 : 2;
  if (mode_idx >= mode_count) mode_idx = 1;
  if (ImGui::Combo(label("Anti-Fade Tier", "反虚化档位"), &mode_idx,
          cn ? modes_zh : modes_en, mode_count)) {
    const auto chosen = SanitizeAntiFadeMode(mode_idx);
    g_fade_runtime.set_mode(chosen);
    SaveConfigInt(L"General", L"AntiFadeMode", static_cast<int>(chosen));
    std::lock_guard lock(g_ui_state_mutex);
    g_hotkey_controller.ClearPhotoModeOverride();
  }

  bool photo_active = false;
  HotkeyBindings bindings;
  {
    std::lock_guard lock(g_ui_state_mutex);
    photo_active = g_hotkey_controller.photo_mode_active();
    bindings = g_hotkey_controller.bindings();
  }

  if (ImGui::Button(photo_active
              ? label("Exit Photo Mode", "退出鉴赏/拍照模式")
              : label("Enter Photo Mode (All ON)", "一键鉴赏/拍照模式 (全开)"))) {
    FeatureSwitchState next_state;
    {
      std::lock_guard lock(g_ui_state_mutex);
      next_state = g_hotkey_controller.TogglePhotoMode(CurrentFeatureState());
    }
    ApplyFeatureState(next_state, false);
  }
  ImGui::SameLine();
  ImGui::TextDisabled("[%s]", FormatVirtualKeyName(bindings.photo_mode_vk).c_str());

  bool auto_menu = g_uid_hide_runtime.menu_detector_enabled();
  if (ImGui::Checkbox(
          label("Auto-Suspend in Menus (Fix Weapon/Char UI)",
              "角色/武器培养界面自动暂停反虚化"),
          &auto_menu)) {
    g_uid_hide_runtime.set_menu_detector_enabled(auto_menu);
    g_fade_runtime.set_menu_suspended(g_uid_hide_runtime.menu_suspended());
    SaveConfigFlag(L"General", L"AutoMenuSuspend", auto_menu);
  }

  bool hide_uid = g_uid_hide_runtime.enabled();
  if (ImGui::Checkbox(label("Hide Bottom-Right UID", "隐藏右下角 UID"), &hide_uid)) {
    g_uid_hide_runtime.set_enabled(hide_uid);
    SaveConfigFlag(L"General", L"HideUID", hide_uid);
    std::lock_guard lock(g_ui_state_mutex);
    g_hotkey_controller.ClearPhotoModeOverride();
  }

  bool hide_water = g_underwater_runtime.enabled();
  if (ImGui::Checkbox(
          label("Remove Underwater Mosaic", "去除水下马赛克扭曲"), &hide_water)) {
    g_underwater_runtime.set_enabled(hide_water);
    SaveConfigFlag(L"General", L"HideUnderwaterDistortion", hide_water);
    std::lock_guard lock(g_ui_state_mutex);
    g_hotkey_controller.ClearPhotoModeOverride();
  }

  // --- 快捷键与界面设置 ---
  ImGui::Separator();
  ImGui::TextUnformatted(label("Hotkeys & UX", "快捷键与交互"));
  bool hk = g_hotkeys_enabled.load(std::memory_order_relaxed);
  if (ImGui::Checkbox(label("Enable Global Hotkeys", "启用游戏内快捷键"), &hk)) {
    g_hotkeys_enabled.store(hk, std::memory_order_relaxed);
    SaveConfigFlag(L"Hotkeys", L"EnableHotkeys", hk);
  }
  ImGui::SameLine();
  bool toast = g_toast_enabled.load(std::memory_order_relaxed);
  if (ImGui::Checkbox(label("Show Toast HUD", "显示右上角提示"), &toast)) {
    g_toast_enabled.store(toast, std::memory_order_relaxed);
    SaveConfigFlag(L"UI", L"ShowToast", toast);
  }
  ImGui::TextDisabled("Photo: %s | Anti-Fade: %s | UID: %s | Water: %s",
      FormatVirtualKeyName(bindings.photo_mode_vk).c_str(),
      FormatVirtualKeyName(bindings.cycle_antifade_vk).c_str(),
      FormatVirtualKeyName(bindings.toggle_uid_vk).c_str(),
      FormatVirtualKeyName(bindings.toggle_underwater_vk).c_str());

  bool ui_cn = cn;
  if (ImGui::Checkbox(
          label("Chinese Labels (Requires Language=zh-CN in ReShade)",
              "使用简体中文界面（需 ReShade 开启中文）"),
          &ui_cn)) {
    g_chinese_ui.store(ui_cn, std::memory_order_relaxed);
    SaveConfigFlag(L"UI", L"ChineseUI", ui_cn);
  }

  // --- 实时健康诊断仪表盘与磁盘缓存 ---
  ImGui::Separator();
  ImGui::TextUnformatted(label("Live Health & Disk Cache", "实时健康诊断与磁盘缓存"));
  const auto fade = g_fade_runtime.health_snapshot();
  const auto uid_stats = g_uid_hide_runtime.telemetry_snapshot();
  const auto menu_stats = g_uid_hide_runtime.menu_telemetry_snapshot();
  const auto water_stats = g_underwater_runtime.telemetry_snapshot();

  ImGui::Text("Menu Guard: %s (Hdr=%d Cur=%d Left=%u Hud=%d Ping=%d UI=%u)",
      menu_stats.menu_suspended ? "IN MENU (PAUSED)" : "GAMEPLAY (ACTIVE)",
      menu_stats.last_frame.has_top_left_header ? 1 : 0,
      menu_stats.last_frame.has_top_right_currency ? 1 : 0,
      menu_stats.last_frame.left_menu_panel_draws,
      menu_stats.last_frame.has_bottom_center_hud ? 1 : 0,
      menu_stats.last_frame.has_top_right_ping ? 1 : 0,
      menu_stats.last_frame.total_ui_text_draws);
  ImGui::Text("DX12 Devices: %llu | Scanned PS: %llu | Matched: %llu | Failed: %llu",
      static_cast<unsigned long long>(fade.active_devices),
      static_cast<unsigned long long>(fade.scanned_pixel_shaders),
      static_cast<unsigned long long>(fade.matched_shaders_total),
      static_cast<unsigned long long>(fade.replacements_failed_total));
  ImGui::Text("Live PSOs -> Solid(1.0): %llu | Soft(0.5): %llu | Binds: %llu",
      static_cast<unsigned long long>(fade.live_solid_pipelines),
      static_cast<unsigned long long>(fade.live_soft_pipelines),
      static_cast<unsigned long long>(fade.replacement_binds_total));
  ImGui::Text("Disk Cache: %s | Hits: %llu | Misses: %llu | Writes: %llu | Files: %llu",
      fade.disk_cache.enabled ? "ON" : "OFF",
      static_cast<unsigned long long>(fade.disk_cache.disk_hits),
      static_cast<unsigned long long>(fade.disk_cache.disk_misses),
      static_cast<unsigned long long>(fade.disk_cache.disk_writes),
      static_cast<unsigned long long>(fade.disk_cache.cached_files_estimate));
  ImGui::Text("Draw Filters -> UID Skipped: %llu | Underwater Skipped: %llu",
      static_cast<unsigned long long>(uid_stats.skipped_draws_total),
      static_cast<unsigned long long>(water_stats.skipped_draws_total));

  if (ImGui::Button(label("Clear Disk Cache", "清空磁盘缓存"))) {
    const auto removed = g_fade_runtime.ClearDiskCache();
    std::lock_guard lock(g_ui_state_mutex);
    g_last_action_status =
        "Cleared " + std::to_string(removed) + " disk cache file(s).";
  }
  ImGui::SameLine();
  if (ImGui::Button(label("Export Diagnostic Report", "导出版本兼容诊断"))) {
    ExportDiagnosticReport();
  }

  std::string status_copy;
  {
    std::lock_guard lock(g_ui_state_mutex);
    status_copy = g_last_action_status;
  }
  if (!status_copy.empty()) {
    ImGui::TextWrapped("%s", status_copy.c_str());
  }
}

void LogVariantStartup() {
  Log(reshade::log::level::info,
      std::string("loaded WuWaClearView DX12 runtime") +
          "; version=" WUWA_CLEARVIEW_VERSION +
          "; build=" WUWA_CLEARVIEW_BUILD_COMMIT +
          "; config=" + ConfigPath().string());
}

void OnLastDeviceDestroyed() {}

}  // namespace wuwa_tfr::variant
