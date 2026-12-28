// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView (derived from WuwaTFR)

#include "clearview/clearview_fade_runtime.hpp"

#ifdef _WIN32
#include "device_activity_state.hpp"
#include "dxc_bridge.hpp"
#include "fade_primitive_detector.hpp"
#include "internal_pipeline_event.hpp"
#include "pipeline_replacement_coordinator.hpp"
#include "pixel_shader_identity.hpp"
#include "preparation_context_pool.hpp"
#include "shader_preparation_outcome.hpp"
#include "single_flight_cache.hpp"
#include "target_dither_bypass.hpp"

#include <atomic>
#include <cstddef>
#include <cstdint>
#include <exception>
#include <memory>
#include <optional>
#include <string>
#include <utility>
#include <vector>

namespace wuwa_tfr::clearview {
namespace {

using namespace reshade::api;
using DeviceId = std::uintptr_t;

DeviceId DeviceKey(device* value) noexcept {
  return reinterpret_cast<DeviceId>(value);
}

struct PreparedVariants {
  std::shared_ptr<const std::vector<std::uint8_t>> solid_bytecode;
  std::shared_ptr<const std::vector<std::uint8_t>> soft_bytecode;
};

struct PreparedVariantsPayloadBytes {
  std::size_t operator()(const PreparedVariants& state) const noexcept {
    std::size_t total = 0;
    if (state.solid_bytecode) total += state.solid_bytecode->size();
    if (state.soft_bytecode) total += state.soft_bytecode->size();
    return total;
  }
};

constexpr std::size_t kDxcContextPoolCapacity = 4;

std::optional<pipeline> CreateReplacementPipeline(device* owner,
    pipeline_layout layout, std::uint32_t count,
    const pipeline_subobject* subobjects, const shader_desc* original,
    const std::shared_ptr<const std::vector<std::uint8_t>>& bytecode) {
  if (!bytecode || bytecode->empty()) return std::nullopt;
  std::vector<pipeline_subobject> replacement_subobjects(
      subobjects, subobjects + count);
  shader_desc replacement_shader = *original;
  replacement_shader.code = bytecode->data();
  replacement_shader.code_size = bytecode->size();
  bool replaced = false;
  for (auto& subobject : replacement_subobjects) {
    if (subobject.type == pipeline_subobject_type::pixel_shader &&
        subobject.data == original) {
      subobject.data = &replacement_shader;
      replaced = true;
    }
  }
  if (!replaced) return std::nullopt;

  pipeline replacement{};
  ScopedInternalPipelineEvent internal(InternalPipelineEventKind::Create);
  if (!owner->create_pipeline(
          layout, count, replacement_subobjects.data(), &replacement) ||
      replacement.handle == 0) {
    return std::nullopt;
  }
  return replacement;
}

}  // namespace

struct ClearViewFadeRuntime::Impl {
  SingleFlightCache<std::uint64_t, PreparedVariants, std::hash<std::uint64_t>,
      PreparedVariantsPayloadBytes> prepared;
  DiskShaderCache disk_cache;
  std::filesystem::path dxc_runtime_directory;
  PreparationContextPool<DxcBridge> dxc_pool;
  std::atomic<std::uint32_t> device_count{0};
  DeviceActivityState<DeviceId> activity;
  PipelineReplacementCoordinator<DeviceId, pipeline> solid_replacements;
  PipelineReplacementCoordinator<DeviceId, pipeline> soft_replacements;
  std::atomic<std::uint8_t> mode{
      static_cast<std::uint8_t>(AntiFadeMode::FullSolid)};
  std::atomic<bool> soft_mode_enabled{true};
  std::atomic<bool> preserve_zero_hide{false};
  std::atomic<bool> menu_suspended{false};

  std::atomic<std::uint64_t> scanned_pixel_shaders{0};
  std::atomic<std::uint64_t> matched_shaders{0};
  std::atomic<std::uint64_t> prepared_solid{0};
  std::atomic<std::uint64_t> prepared_soft{0};
  std::atomic<std::uint64_t> replacements_created{0};
  std::atomic<std::uint64_t> replacements_failed{0};
  std::atomic<std::uint64_t> replacement_binds{0};

  Impl()
      : dxc_pool(kDxcContextPoolCapacity, [this] {
          return std::make_unique<DxcBridge>(dxc_runtime_directory);
        }) {}

  PreparedVariants PrepareOne(std::uint64_t hash, const shader_desc& original) {
    PreparedVariants state;
    const bool build_soft = soft_mode_enabled.load(std::memory_order_relaxed);

    // 1. 优先查磁盘持久化缓存（命中时跳过昂贵的 DXC 反汇编与重汇编）
    if (auto cached = disk_cache.Load(hash, build_soft)) {
      if (cached->verdict == DiskCacheVerdict::Patched &&
          !cached->solid_bytecode.empty()) {
        matched_shaders.fetch_add(1, std::memory_order_relaxed);
        state.solid_bytecode = std::make_shared<std::vector<std::uint8_t>>(
            std::move(cached->solid_bytecode));
        prepared_solid.fetch_add(1, std::memory_order_relaxed);
        if (build_soft && !cached->soft_bytecode.empty()) {
          state.soft_bytecode = std::make_shared<std::vector<std::uint8_t>>(
              std::move(cached->soft_bytecode));
          prepared_soft.fetch_add(1, std::memory_order_relaxed);
        }
      }
      return state;
    }

    // 2. 磁盘未命中：通过 DXC 进行完整结构检测与微创补丁
    bool matches = false;
    bool analysis_reached_verdict = false;
    try {
      auto dxc = dxc_pool.Acquire();
      if (dxc && dxc->available()) {
        const auto inspected =
            dxc->InspectShader(original.code, original.code_size);
        if (inspected.success) {
          const FadePrimitiveDiagnostic diagnostic =
              AnalyzeFadePrimitiveV1(inspected.original_ir);
          analysis_reached_verdict = !diagnostic.incomplete;
          matches = !diagnostic.instances.empty();

          if (!diagnostic.incomplete && !matches) {
            // 确定不含目标虚化原语，落盘 NoMatch 避免下次重启重复反汇编
            DiskCacheEntry neg_entry;
            neg_entry.verdict = DiskCacheVerdict::NoMatch;
            disk_cache.Store(hash, neg_entry);
          } else if (!diagnostic.incomplete && matches) {
            matched_shaders.fetch_add(1, std::memory_order_relaxed);

            // 生成完全实心档位（1.0）
            const bool zero_hide =
                preserve_zero_hide.load(std::memory_order_relaxed);
            const auto solid_patch =
                PatchAllVerifiedFadePrimitiveInstancesPreFadeOperand(
                    inspected.original_ir, diagnostic, kPreFadeRewriteLiteral,
                    zero_hide);
            if (solid_patch.success &&
                solid_patch.verified_instance_count ==
                    diagnostic.instances.size() &&
                solid_patch.patched_instance_count ==
                    diagnostic.instances.size()) {
              auto solid_bytes = std::make_shared<std::vector<std::uint8_t>>();
              std::string error;
              DxilAssemblyValidationOutput val_out;
              if (dxc->AssembleAndValidate(
                      solid_patch.llvm_ir, *solid_bytes, error, val_out)) {
                state.solid_bytecode = solid_bytes;
                prepared_solid.fetch_add(1, std::memory_order_relaxed);

                // 利用同一份已反汇编的 IR 直接生成柔和防穿模档位（0.5）
                if (build_soft) {
                  const auto soft_patch =
                      PatchAllVerifiedFadePrimitiveInstancesPreFadeOperand(
                          inspected.original_ir, diagnostic,
                          kPreFadeSoftRewriteLiteral, zero_hide);
                  if (soft_patch.success &&
                      soft_patch.verified_instance_count ==
                          diagnostic.instances.size() &&
                      soft_patch.patched_instance_count ==
                          diagnostic.instances.size()) {
                    auto soft_bytes =
                        std::make_shared<std::vector<std::uint8_t>>();
                    std::string soft_err;
                    DxilAssemblyValidationOutput soft_val;
                    if (dxc->AssembleAndValidate(soft_patch.llvm_ir,
                            *soft_bytes, soft_err, soft_val)) {
                      state.soft_bytecode = soft_bytes;
                      prepared_soft.fetch_add(1, std::memory_order_relaxed);
                    }
                  }
                }

                // 持久化落盘
                DiskCacheEntry pos_entry;
                pos_entry.verdict = DiskCacheVerdict::Patched;
                pos_entry.solid_bytecode = *state.solid_bytecode;
                if (state.soft_bytecode) {
                  pos_entry.soft_bytecode = *state.soft_bytecode;
                }
                disk_cache.Store(hash, pos_entry);
              }
            }
          }
        }
      }
    } catch (...) {
    }

    if (ShaderPreparationIsFailure(ClassifyShaderPreparation(
            analysis_reached_verdict, matches,
            state.solid_bytecode != nullptr))) {
      replacements_failed.fetch_add(1, std::memory_order_relaxed);
    }
    return state;
  }

  PreparedVariants Prepare(std::uint64_t hash, const shader_desc& original) {
    return prepared.GetOrPrepare(
        hash, [&] { return PrepareOne(hash, original); },
        [&] {
          replacements_failed.fetch_add(1, std::memory_order_relaxed);
          return PreparedVariants{};
        });
  }
};

ClearViewFadeRuntime::ClearViewFadeRuntime() : impl_(new Impl()) {}
ClearViewFadeRuntime::~ClearViewFadeRuntime() { delete impl_; }

void ClearViewFadeRuntime::set_dxc_runtime_directory(
    std::filesystem::path addon_directory) {
  impl_->dxc_runtime_directory = std::move(addon_directory);
}

void ClearViewFadeRuntime::configure_disk_cache(
    std::filesystem::path cache_directory, bool enabled) {
  const std::uint64_t tag = DiskShaderCache::kEngineSchemaTag ^
      (impl_->preserve_zero_hide.load(std::memory_order_relaxed)
              ? 0x0001000000000000ull
              : 0ull);
  impl_->disk_cache.Configure(std::move(cache_directory), enabled, tag);
}

void ClearViewFadeRuntime::set_soft_mode_enabled(bool enabled) noexcept {
  impl_->soft_mode_enabled.store(enabled, std::memory_order_relaxed);
  if (!enabled && mode() == AntiFadeMode::SoftAntiClip) {
    set_mode(AntiFadeMode::FullSolid);
  }
}

bool ClearViewFadeRuntime::soft_mode_enabled() const noexcept {
  return impl_->soft_mode_enabled.load(std::memory_order_relaxed);
}

void ClearViewFadeRuntime::set_preserve_zero_hide(bool enabled) noexcept {
  impl_->preserve_zero_hide.store(enabled, std::memory_order_relaxed);
}

bool ClearViewFadeRuntime::preserve_zero_hide() const noexcept {
  return impl_->preserve_zero_hide.load(std::memory_order_relaxed);
}

void ClearViewFadeRuntime::set_menu_suspended(bool suspended) noexcept {
  impl_->menu_suspended.store(suspended, std::memory_order_relaxed);
}

bool ClearViewFadeRuntime::menu_suspended() const noexcept {
  return impl_->menu_suspended.load(std::memory_order_relaxed);
}

AntiFadeMode ClearViewFadeRuntime::mode() const noexcept {
  return SanitizeAntiFadeMode(
      static_cast<int>(impl_->mode.load(std::memory_order_relaxed)));
}

void ClearViewFadeRuntime::set_mode(AntiFadeMode value) noexcept {
  if (value == AntiFadeMode::SoftAntiClip && !soft_mode_enabled()) {
    value = AntiFadeMode::FullSolid;
  }
  impl_->mode.store(static_cast<std::uint8_t>(value),
      std::memory_order_relaxed);
}

std::uint64_t ClearViewFadeRuntime::ClearDiskCache() {
  return impl_->disk_cache.ClearAll();
}

ClearViewFadeHealthSnapshot ClearViewFadeRuntime::health_snapshot() const {
  const auto mem_cache = impl_->prepared.GetSnapshot();
  return {
      impl_->scanned_pixel_shaders.load(std::memory_order_relaxed),
      static_cast<std::uint64_t>(mem_cache.completed_entries),
      static_cast<std::uint64_t>(mem_cache.retained_payload_bytes),
      static_cast<std::uint64_t>(mem_cache.in_flight_entries),
      static_cast<std::uint64_t>(impl_->solid_replacements.RetainedSize()),
      static_cast<std::uint64_t>(impl_->soft_replacements.RetainedSize()),
      impl_->device_count.load(std::memory_order_relaxed),
      impl_->matched_shaders.load(std::memory_order_relaxed),
      impl_->prepared_solid.load(std::memory_order_relaxed),
      impl_->prepared_soft.load(std::memory_order_relaxed),
      impl_->replacements_created.load(std::memory_order_relaxed),
      impl_->replacements_failed.load(std::memory_order_relaxed),
      impl_->replacement_binds.load(std::memory_order_relaxed),
      impl_->disk_cache.stats(),
  };
}

void ClearViewFadeRuntime::OnInitDevice(device* owner) {
  if (!owner || owner->get_api() != device_api::d3d12) return;
  if (impl_->activity.Activate(DeviceKey(owner))) {
    impl_->device_count.fetch_add(1, std::memory_order_relaxed);
  }
}

void ClearViewFadeRuntime::OnDestroyDevice(device* owner) {
  if (!owner || owner->get_api() != device_api::d3d12) return;
  bool should_drain = false;
  {
    auto teardown = impl_->activity.Deactivate(DeviceKey(owner));
    if (!teardown) return;
    const auto destroy_fn = [owner](pipeline replacement) {
      ScopedInternalPipelineEvent internal(InternalPipelineEventKind::Destroy);
      owner->destroy_pipeline(replacement);
    };
    impl_->solid_replacements.OnDestroyOwner(DeviceKey(owner), destroy_fn);
    impl_->soft_replacements.OnDestroyOwner(DeviceKey(owner), destroy_fn);
    should_drain =
        impl_->device_count.fetch_sub(1, std::memory_order_acq_rel) == 1;
  }
  if (should_drain) {
    impl_->dxc_pool.Drain();
  }
}

void ClearViewFadeRuntime::OnInitPipeline(device* owner, pipeline_layout layout,
    std::uint32_t count, const pipeline_subobject* subobjects,
    pipeline application) {
  if (IsInternalPipelineEvent(InternalPipelineEventKind::Create) || !owner ||
      application.handle == 0)
    return;
  auto active = impl_->activity.Acquire(DeviceKey(owner));
  if (!active) return;

  const shader_desc* original = nullptr;
  std::uint64_t hash = 0;
  const bool has_pixel_shader =
      FindDxilPixelShader(count, subobjects, original, hash);
  if (has_pixel_shader) {
    impl_->scanned_pixel_shaders.fetch_add(1, std::memory_order_relaxed);
  }

  PreparedVariants variants;
  bool prepared_called = false;
  const auto ensure_prepared = [&]() -> const PreparedVariants& {
    if (!prepared_called && has_pixel_shader) {
      variants = impl_->Prepare(hash, *original);
      prepared_called = true;
    }
    return variants;
  };

  const auto destroy_replacement = [owner](pipeline replacement) {
    ScopedInternalPipelineEvent internal(InternalPipelineEventKind::Destroy);
    owner->destroy_pipeline(replacement);
  };

  // 1. 构建并发布「完全实心 (1.0)」替换管线
  const auto solid_result = impl_->solid_replacements.OnInit(
      DeviceKey(owner), application.handle, has_pixel_shader ? hash : 0,
      [&]() -> std::optional<pipeline> {
        if (!has_pixel_shader) return std::nullopt;
        const auto& v = ensure_prepared();
        if (!v.solid_bytecode) return std::nullopt;
        auto created = CreateReplacementPipeline(
            owner, layout, count, subobjects, original, v.solid_bytecode);
        if (!created) {
          impl_->replacements_failed.fetch_add(1, std::memory_order_relaxed);
        }
        return created;
      },
      destroy_replacement);

  if (solid_result ==
      PipelineReplacementCoordinator<DeviceId, pipeline>::InitResult::Published) {
    impl_->replacements_created.fetch_add(1, std::memory_order_relaxed);
  }

  // 2. 若已启用柔和防穿模且生成了 0.5 字节码，同步构建并发布「柔和防穿模 (0.5)」替换管线
  if (has_pixel_shader &&
      impl_->soft_mode_enabled.load(std::memory_order_relaxed)) {
    const auto& v = ensure_prepared();
    if (v.soft_bytecode) {
      const auto soft_result = impl_->soft_replacements.OnInit(
          DeviceKey(owner), application.handle, hash,
          [&]() -> std::optional<pipeline> {
            return CreateReplacementPipeline(
                owner, layout, count, subobjects, original, v.soft_bytecode);
          },
          destroy_replacement);
      if (soft_result == PipelineReplacementCoordinator<DeviceId,
                             pipeline>::InitResult::Published) {
        impl_->replacements_created.fetch_add(1, std::memory_order_relaxed);
      }
    }
  }
}

void ClearViewFadeRuntime::OnDestroyPipeline(
    device* owner, pipeline application) {
  if (IsInternalPipelineEvent(InternalPipelineEventKind::Destroy) || !owner ||
      application.handle == 0)
    return;
  auto active = impl_->activity.Acquire(DeviceKey(owner));
  if (!active) return;
  const auto destroy_fn = [owner](pipeline replacement) {
    ScopedInternalPipelineEvent internal(InternalPipelineEventKind::Destroy);
    owner->destroy_pipeline(replacement);
  };
  impl_->solid_replacements.OnDestroyPipeline(
      DeviceKey(owner), application.handle, destroy_fn);
  impl_->soft_replacements.OnDestroyPipeline(
      DeviceKey(owner), application.handle, destroy_fn);
}

void ClearViewFadeRuntime::OnBindPipeline(command_list* list,
    pipeline_stage stages, pipeline application) {
  if (IsInternalPipelineEvent(InternalPipelineEventKind::Bind) || !list ||
      (stages & pipeline_stage::pixel_shader) != pipeline_stage::pixel_shader)
    return;

  const AntiFadeMode active_mode = mode();
  if (active_mode == AntiFadeMode::Off ||
      impl_->menu_suspended.load(std::memory_order_relaxed))
    return;

  device* owner = list->get_device();
  if (!owner) return;

  const auto bind_fn = [&](pipeline replacement) {
    ScopedInternalPipelineEvent internal(InternalPipelineEventKind::Bind);
    list->bind_pipeline(stages, replacement);
    impl_->replacement_binds.fetch_add(1, std::memory_order_relaxed);
  };

  if (active_mode == AntiFadeMode::SoftAntiClip) {
    if (impl_->soft_replacements.OnBind(
            DeviceKey(owner), application.handle, bind_fn)) {
      return;
    }
    // 若该管线尚未生成 Soft 变体，优雅回退到 FullSolid 避免局部闪回原版虚化
  }
  impl_->solid_replacements.OnBind(
      DeviceKey(owner), application.handle, bind_fn);
}

}  // namespace wuwa_tfr::clearview
#endif
