// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView

#include "clearview/disk_shader_cache.hpp"
#include "test_check.hpp"

#include <chrono>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <vector>

using namespace wuwa_tfr::clearview;

int main() {
  const auto unique_tag = static_cast<std::uint64_t>(
      std::chrono::steady_clock::now().time_since_epoch().count());
  const auto temp_dir = std::filesystem::temp_directory_path() /
      ("wwcv_disk_cache_test_" + std::to_string(unique_tag));

  DiskShaderCache cache;
  cache.Configure(temp_dir, true, 0x1122334455667788ull);

  // 1. 首次查询未命中
  CHECK(!cache.Load(0xABCDEF01ull, true).has_value());
  CHECK(cache.stats().disk_misses == 1);

  // 2. 写入 Patched（含 solid + soft）并验证命中
  DiskCacheEntry patched;
  patched.verdict = DiskCacheVerdict::Patched;
  patched.solid_bytecode = {0x44, 0x58, 0x42, 0x43, 0x01, 0x02, 0x03, 0x04};
  patched.soft_bytecode = {0x44, 0x58, 0x42, 0x43, 0x09, 0x08, 0x07, 0x06};
  CHECK(cache.Store(0xABCDEF01ull, patched));

  const auto loaded = cache.Load(0xABCDEF01ull, true);
  CHECK(loaded.has_value());
  CHECK(loaded->verdict == DiskCacheVerdict::Patched);
  CHECK(loaded->solid_bytecode == patched.solid_bytecode);
  CHECK(loaded->soft_bytecode == patched.soft_bytecode);

  // 3. 写入仅含 solid 的缓存，在要求 soft 时视为未命中、不要求 soft 时命中
  DiskCacheEntry solid_only;
  solid_only.verdict = DiskCacheVerdict::Patched;
  solid_only.solid_bytecode = {1, 2, 3, 4, 5};
  CHECK(cache.Store(0xABCDEF02ull, solid_only));
  CHECK(!cache.Load(0xABCDEF02ull, true).has_value());
  CHECK(cache.Load(0xABCDEF02ull, false).has_value());

  // 4. 写入 NoMatch 缓存并验证命中
  DiskCacheEntry nomatch;
  nomatch.verdict = DiskCacheVerdict::NoMatch;
  CHECK(cache.Store(0xABCDEF03ull, nomatch));
  const auto loaded_nomatch = cache.Load(0xABCDEF03ull, true);
  CHECK(loaded_nomatch.has_value());
  CHECK(loaded_nomatch->verdict == DiskCacheVerdict::NoMatch);
  CHECK(loaded_nomatch->solid_bytecode.empty());

  // 5. 引擎 schema 版本升级后，旧缓存应自动失效
  DiskShaderCache upgraded;
  upgraded.Configure(temp_dir, true, 0x9999999999999999ull);
  CHECK(!upgraded.Load(0xABCDEF01ull, true).has_value());
  CHECK(upgraded.stats().disk_corrupt_or_stale >= 1);

  // 6. 模拟磁盘文件损坏（翻转最后一个字节），校验和必须拦截
  const auto file_path = temp_dir / "00000000abcdef01.wwcv";
  {
    std::fstream f(file_path, std::ios::binary | std::ios::in | std::ios::out);
    CHECK(f.is_open());
    f.seekg(-1, std::ios::end);
    char b = 0;
    f.read(&b, 1);
    b ^= static_cast<char>(0xFF);
    f.seekp(-1, std::ios::end);
    f.write(&b, 1);
  }
  CHECK(!cache.Load(0xABCDEF01ull, true).has_value());
  CHECK(cache.stats().disk_corrupt_or_stale >= 1);

  // 7. 清空缓存并清理测试目录
  const std::uint64_t cleared = cache.ClearAll();
  CHECK(cleared == 3);
  CHECK(cache.stats().cached_files_estimate == 0);

  std::error_code ec;
  std::filesystem::remove_all(temp_dir, ec);
  return 0;
}
