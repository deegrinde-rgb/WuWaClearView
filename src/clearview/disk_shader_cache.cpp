// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView (derived from WuwaTFR)

#include "clearview/disk_shader_cache.hpp"

#include <cstdio>
#include <cstring>
#include <fstream>
#include <iomanip>
#include <sstream>
#include <system_error>

#ifdef _WIN32
#include <Windows.h>
#endif

namespace wuwa_tfr::clearview {
namespace {

constexpr std::uint32_t kCacheMagic = 0x56435757u;  // "WWCV" little-endian
constexpr std::size_t kMaxPayloadBytes = 16u * 1024u * 1024u;  // 16 MB 防御上限

#pragma pack(push, 1)
struct CacheFileHeader {
  std::uint32_t magic = kCacheMagic;
  std::uint32_t format_version = DiskShaderCache::kFormatVersion;
  std::uint64_t engine_tag = 0;
  std::uint64_t shader_hash = 0;
  std::uint8_t verdict = 0;
  std::uint8_t flags = 0;  // bit 0: has_soft_bytecode
  std::uint16_t reserved = 0;
  std::uint32_t solid_size = 0;
  std::uint32_t soft_size = 0;
  std::uint64_t payload_fnv1a64 = 0;
};
#pragma pack(pop)

static_assert(sizeof(CacheFileHeader) == 44);

std::uint64_t Fnv1a64Update(
    std::uint64_t hash, const std::uint8_t* data, std::size_t size) noexcept {
  for (std::size_t i = 0; i < size; ++i) {
    hash ^= data[i];
    hash *= 1099511628211ull;
  }
  return hash;
}

std::uint64_t ComputePayloadChecksum(const DiskCacheEntry& entry) noexcept {
  std::uint64_t hash = 14695981039346656037ull;
  if (!entry.solid_bytecode.empty()) {
    hash = Fnv1a64Update(
        hash, entry.solid_bytecode.data(), entry.solid_bytecode.size());
  }
  if (!entry.soft_bytecode.empty()) {
    hash = Fnv1a64Update(
        hash, entry.soft_bytecode.data(), entry.soft_bytecode.size());
  }
  return hash;
}

std::string FormatHashHex(std::uint64_t value) {
  std::ostringstream oss;
  oss << std::hex << std::setfill('0') << std::setw(16) << value;
  return oss.str();
}

std::uint64_t CountCacheFiles(const std::filesystem::path& directory) noexcept {
  std::error_code ec;
  if (directory.empty() || !std::filesystem::exists(directory, ec)) return 0;
  std::uint64_t count = 0;
  for (const auto& entry :
      std::filesystem::directory_iterator(directory, ec)) {
    if (ec) break;
    if (entry.is_regular_file(ec) && entry.path().extension() == L".wwcv")
      ++count;
  }
  return count;
}

bool AtomicReplaceFile(const std::filesystem::path& temp_path,
    const std::filesystem::path& target_path) noexcept {
#ifdef _WIN32
  if (MoveFileExW(temp_path.c_str(), target_path.c_str(),
          MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) {
    return true;
  }
  DeleteFileW(temp_path.c_str());
  return false;
#else
  std::error_code ec;
  std::filesystem::rename(temp_path, target_path, ec);
  if (ec) {
    std::filesystem::remove(temp_path, ec);
    return false;
  }
  return true;
#endif
}

}  // namespace

void DiskShaderCache::Configure(std::filesystem::path directory, bool enabled,
    std::uint64_t engine_tag) {
  std::lock_guard lock(mutex_);
  directory_ = std::move(directory);
  engine_tag_ = engine_tag;
  enabled_.store(enabled, std::memory_order_relaxed);
  if (enabled && !directory_.empty()) {
    std::error_code ec;
    std::filesystem::create_directories(directory_, ec);
    cached_files_estimate_.store(
        CountCacheFiles(directory_), std::memory_order_relaxed);
  } else {
    cached_files_estimate_.store(0, std::memory_order_relaxed);
  }
}

std::filesystem::path DiskShaderCache::directory() const {
  std::lock_guard lock(mutex_);
  return directory_;
}

std::filesystem::path DiskShaderCache::EntryPathLocked(
    std::uint64_t shader_hash) const {
  return directory_ / (FormatHashHex(shader_hash) + ".wwcv");
}

std::optional<DiskCacheEntry> DiskShaderCache::Load(
    std::uint64_t shader_hash, bool require_soft_variant) const {
  if (!enabled_.load(std::memory_order_relaxed)) return std::nullopt;

  std::filesystem::path path;
  std::uint64_t expected_tag = 0;
  {
    std::lock_guard lock(mutex_);
    if (directory_.empty()) return std::nullopt;
    path = EntryPathLocked(shader_hash);
    expected_tag = engine_tag_;
  }

  std::ifstream input(path, std::ios::binary | std::ios::ate);
  if (!input.is_open()) {
    disk_misses_.fetch_add(1, std::memory_order_relaxed);
    return std::nullopt;
  }

  const std::streamoff total_size = input.tellg();
  if (total_size < static_cast<std::streamoff>(sizeof(CacheFileHeader))) {
    disk_corrupt_or_stale_.fetch_add(1, std::memory_order_relaxed);
    return std::nullopt;
  }
  input.seekg(0, std::ios::beg);

  CacheFileHeader header{};
  if (!input.read(reinterpret_cast<char*>(&header), sizeof(header))) {
    disk_corrupt_or_stale_.fetch_add(1, std::memory_order_relaxed);
    return std::nullopt;
  }

  if (header.magic != kCacheMagic ||
      header.format_version != kFormatVersion ||
      header.engine_tag != expected_tag ||
      header.shader_hash != shader_hash ||
      (header.verdict != static_cast<std::uint8_t>(DiskCacheVerdict::NoMatch) &&
          header.verdict != static_cast<std::uint8_t>(DiskCacheVerdict::Patched)) ||
      header.solid_size > kMaxPayloadBytes ||
      header.soft_size > kMaxPayloadBytes) {
    disk_corrupt_or_stale_.fetch_add(1, std::memory_order_relaxed);
    return std::nullopt;
  }

  const std::uint64_t expected_file_size =
      static_cast<std::uint64_t>(sizeof(CacheFileHeader)) +
      header.solid_size + header.soft_size;
  if (static_cast<std::uint64_t>(total_size) != expected_file_size) {
    disk_corrupt_or_stale_.fetch_add(1, std::memory_order_relaxed);
    return std::nullopt;
  }

  DiskCacheEntry entry;
  entry.verdict = static_cast<DiskCacheVerdict>(header.verdict);
  if (entry.verdict == DiskCacheVerdict::Patched) {
    if (header.solid_size == 0) {
      disk_corrupt_or_stale_.fetch_add(1, std::memory_order_relaxed);
      return std::nullopt;
    }
    if (require_soft_variant &&
        ((header.flags & 0x01u) == 0 || header.soft_size == 0)) {
      // 旧缓存未含柔和档位字节码，视为未命中并触发重编译补全
      disk_misses_.fetch_add(1, std::memory_order_relaxed);
      return std::nullopt;
    }
    entry.solid_bytecode.resize(header.solid_size);
    if (!input.read(reinterpret_cast<char*>(entry.solid_bytecode.data()),
            static_cast<std::streamsize>(header.solid_size))) {
      disk_corrupt_or_stale_.fetch_add(1, std::memory_order_relaxed);
      return std::nullopt;
    }
    if (header.soft_size > 0) {
      entry.soft_bytecode.resize(header.soft_size);
      if (!input.read(reinterpret_cast<char*>(entry.soft_bytecode.data()),
              static_cast<std::streamsize>(header.soft_size))) {
        disk_corrupt_or_stale_.fetch_add(1, std::memory_order_relaxed);
        return std::nullopt;
      }
    }
  } else {
    if (header.solid_size != 0 || header.soft_size != 0) {
      disk_corrupt_or_stale_.fetch_add(1, std::memory_order_relaxed);
      return std::nullopt;
    }
  }

  if (ComputePayloadChecksum(entry) != header.payload_fnv1a64) {
    disk_corrupt_or_stale_.fetch_add(1, std::memory_order_relaxed);
    return std::nullopt;
  }

  disk_hits_.fetch_add(1, std::memory_order_relaxed);
  return entry;
}

bool DiskShaderCache::Store(
    std::uint64_t shader_hash, const DiskCacheEntry& entry) const {
  if (!enabled_.load(std::memory_order_relaxed)) return false;
  if (entry.solid_bytecode.size() > kMaxPayloadBytes ||
      entry.soft_bytecode.size() > kMaxPayloadBytes)
    return false;
  if (entry.verdict == DiskCacheVerdict::Patched && entry.solid_bytecode.empty())
    return false;

  std::filesystem::path target_path;
  std::filesystem::path dir;
  std::uint64_t tag = 0;
  {
    std::lock_guard lock(mutex_);
    if (directory_.empty()) return false;
    dir = directory_;
    target_path = EntryPathLocked(shader_hash);
    tag = engine_tag_;
  }

  std::error_code ec;
  std::filesystem::create_directories(dir, ec);
  if (ec) return false;

  const bool existed_before = std::filesystem::exists(target_path, ec);

  CacheFileHeader header{};
  header.magic = kCacheMagic;
  header.format_version = kFormatVersion;
  header.engine_tag = tag;
  header.shader_hash = shader_hash;
  header.verdict = static_cast<std::uint8_t>(entry.verdict);
  header.flags = entry.soft_bytecode.empty() ? 0u : 0x01u;
  header.solid_size = static_cast<std::uint32_t>(entry.solid_bytecode.size());
  header.soft_size = static_cast<std::uint32_t>(entry.soft_bytecode.size());
  header.payload_fnv1a64 = ComputePayloadChecksum(entry);

  static std::atomic<std::uint64_t> temp_counter{0};
  const std::uint64_t nonce =
      temp_counter.fetch_add(1, std::memory_order_relaxed);
  const std::filesystem::path temp_path =
      target_path.string() + ".tmp." + std::to_string(nonce);

  {
    std::ofstream output(temp_path, std::ios::binary | std::ios::trunc);
    if (!output.is_open()) return false;
    output.write(reinterpret_cast<const char*>(&header), sizeof(header));
    if (!entry.solid_bytecode.empty()) {
      output.write(reinterpret_cast<const char*>(entry.solid_bytecode.data()),
          static_cast<std::streamsize>(entry.solid_bytecode.size()));
    }
    if (!entry.soft_bytecode.empty()) {
      output.write(reinterpret_cast<const char*>(entry.soft_bytecode.data()),
          static_cast<std::streamsize>(entry.soft_bytecode.size()));
    }
    output.flush();
    if (!output.good()) {
      output.close();
      std::filesystem::remove(temp_path, ec);
      return false;
    }
  }

  if (!AtomicReplaceFile(temp_path, target_path)) return false;

  disk_writes_.fetch_add(1, std::memory_order_relaxed);
  if (!existed_before) {
    cached_files_estimate_.fetch_add(1, std::memory_order_relaxed);
  }
  return true;
}

std::uint64_t DiskShaderCache::ClearAll() const {
  std::filesystem::path dir;
  {
    std::lock_guard lock(mutex_);
    dir = directory_;
  }
  std::error_code ec;
  if (dir.empty() || !std::filesystem::exists(dir, ec)) return 0;

  std::uint64_t removed = 0;
  for (const auto& entry : std::filesystem::directory_iterator(dir, ec)) {
    if (ec) break;
    if (!entry.is_regular_file(ec)) continue;
    const auto ext = entry.path().extension();
    if (ext == L".wwcv" || entry.path().string().find(".wwcv.tmp.") != std::string::npos) {
      if (std::filesystem::remove(entry.path(), ec)) ++removed;
    }
  }
  cached_files_estimate_.store(0, std::memory_order_relaxed);
  return removed;
}

DiskCacheStats DiskShaderCache::stats() const noexcept {
  return {
      enabled_.load(std::memory_order_relaxed),
      disk_hits_.load(std::memory_order_relaxed),
      disk_misses_.load(std::memory_order_relaxed),
      disk_writes_.load(std::memory_order_relaxed),
      disk_corrupt_or_stale_.load(std::memory_order_relaxed),
      cached_files_estimate_.load(std::memory_order_relaxed),
  };
}

}  // namespace wuwa_tfr::clearview
