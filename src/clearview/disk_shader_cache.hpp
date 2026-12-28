// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView (derived from WuwaTFR)

#pragma once

#include <atomic>
#include <cstddef>
#include <cstdint>
#include <filesystem>
#include <mutex>
#include <optional>
#include <vector>

namespace wuwa_tfr::clearview {

// 磁盘持久化 DXIL 补丁缓存条目状态：
// - NoMatch: 原着色器不包含已验证的虚化原语（无需重复反汇编分析）
// - Patched: 原着色器已生成并校验通过替换 DXIL 字节码
enum class DiskCacheVerdict : std::uint8_t {
  NoMatch = 0,
  Patched = 1,
};

struct DiskCacheEntry {
  DiskCacheVerdict verdict = DiskCacheVerdict::NoMatch;
  std::vector<std::uint8_t> solid_bytecode;
  std::vector<std::uint8_t> soft_bytecode;
};

struct DiskCacheStats {
  bool enabled = false;
  std::uint64_t disk_hits = 0;
  std::uint64_t disk_misses = 0;
  std::uint64_t disk_writes = 0;
  std::uint64_t disk_corrupt_or_stale = 0;
  std::uint64_t cached_files_estimate = 0;
};

// 持久化磁盘缓存（按原始 PS 哈希 + 补丁引擎格式版本隔离，带 FNV-1a 校验与原子替换写入）
class DiskShaderCache {
 public:
  static constexpr std::uint32_t kFormatVersion = 1;
  static constexpr std::uint64_t kEngineSchemaTag = 0x5757435600010202ull;  // WWCV v1.2.2+

  DiskShaderCache() = default;

  void Configure(std::filesystem::path directory, bool enabled,
      std::uint64_t engine_tag = kEngineSchemaTag);

  bool enabled() const noexcept {
    return enabled_.load(std::memory_order_relaxed);
  }

  void set_enabled(bool enabled) noexcept {
    enabled_.store(enabled, std::memory_order_relaxed);
  }

  std::filesystem::path directory() const;

  // 尝试从磁盘读取并校验缓存；若损坏、版本不匹配或不存在则返回 std::nullopt
  std::optional<DiskCacheEntry> Load(
      std::uint64_t shader_hash, bool require_soft_variant) const;

  // 原子落盘写入缓存条目（仅在确认结构分析完成且结果可靠时调用）
  bool Store(std::uint64_t shader_hash, const DiskCacheEntry& entry) const;

  // 一键清空磁盘缓存目录中的所有 .wwcv 文件
  std::uint64_t ClearAll() const;

  DiskCacheStats stats() const noexcept;

 private:
  std::filesystem::path EntryPathLocked(std::uint64_t shader_hash) const;

  mutable std::mutex mutex_;
  std::filesystem::path directory_;
  std::uint64_t engine_tag_ = kEngineSchemaTag;
  std::atomic<bool> enabled_{false};
  mutable std::atomic<std::uint64_t> disk_hits_{0};
  mutable std::atomic<std::uint64_t> disk_misses_{0};
  mutable std::atomic<std::uint64_t> disk_writes_{0};
  mutable std::atomic<std::uint64_t> disk_corrupt_or_stale_{0};
  mutable std::atomic<std::uint64_t> cached_files_estimate_{0};
};

}  // namespace wuwa_tfr::clearview
