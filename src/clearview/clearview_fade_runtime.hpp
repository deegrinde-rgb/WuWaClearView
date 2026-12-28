// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView (derived from WuwaTFR)

#pragma once

#ifdef _WIN32
#include <reshade.hpp>

#include <cstdint>
#include <filesystem>

#include "clearview/disk_shader_cache.hpp"
#include "clearview/fade_mode.hpp"

namespace wuwa_tfr::clearview {

struct ClearViewFadeHealthSnapshot {
  std::uint64_t scanned_pixel_shaders = 0;
  std::uint64_t shader_cache_entries = 0;
  std::uint64_t shader_cache_bytecode_bytes = 0;
  std::uint64_t preparations_in_flight = 0;
  std::uint64_t live_solid_pipelines = 0;
  std::uint64_t live_soft_pipelines = 0;
  std::uint64_t active_devices = 0;
  std::uint64_t matched_shaders_total = 0;
  std::uint64_t prepared_solid_total = 0;
  std::uint64_t prepared_soft_total = 0;
  std::uint64_t replacements_created_total = 0;
  std::uint64_t replacements_failed_total = 0;
  std::uint64_t replacement_binds_total = 0;
  DiskCacheStats disk_cache{};
};

// 增强型 D3D12 透明滤镜移除运行时：
// 1. 支持多档位切换（完全实心 1.0 / 柔和防穿模 0.5 / 原版关闭），运行期瞬时无卡顿切换；
// 2. 集成磁盘持久化缓存，重复启动跳过 DXC 反汇编/重汇编，消除冷启动卡顿；
// 3. 保留完整 Fail-Closed 与代际 BindLease 安全保护。
class ClearViewFadeRuntime {
 public:
  ClearViewFadeRuntime();
  ~ClearViewFadeRuntime();

  ClearViewFadeRuntime(const ClearViewFadeRuntime&) = delete;
  ClearViewFadeRuntime& operator=(const ClearViewFadeRuntime&) = delete;

  void set_dxc_runtime_directory(std::filesystem::path addon_directory);
  void configure_disk_cache(std::filesystem::path cache_directory, bool enabled);
  void set_soft_mode_enabled(bool enabled) noexcept;
  bool soft_mode_enabled() const noexcept;
  void set_preserve_zero_hide(bool enabled) noexcept;
  bool preserve_zero_hide() const noexcept;
  void set_menu_suspended(bool suspended) noexcept;
  bool menu_suspended() const noexcept;

  AntiFadeMode mode() const noexcept;
  void set_mode(AntiFadeMode mode) noexcept;

  std::uint64_t ClearDiskCache();
  ClearViewFadeHealthSnapshot health_snapshot() const;

  void OnInitDevice(reshade::api::device* owner);
  void OnDestroyDevice(reshade::api::device* owner);
  void OnInitPipeline(reshade::api::device* owner,
      reshade::api::pipeline_layout layout, std::uint32_t count,
      const reshade::api::pipeline_subobject* subobjects,
      reshade::api::pipeline application);
  void OnDestroyPipeline(
      reshade::api::device* owner, reshade::api::pipeline application);
  void OnBindPipeline(reshade::api::command_list* list,
      reshade::api::pipeline_stage stages, reshade::api::pipeline application);

 private:
  struct Impl;
  Impl* impl_;
};

}  // namespace wuwa_tfr::clearview
#endif
