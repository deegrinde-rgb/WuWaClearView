// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView (derived from WuwaTFR)

#pragma once

#include <cstdint>
#include <filesystem>
#include <string>

#ifdef _WIN32
#include <reshade.hpp>
#include "device_activity_state.hpp"
#endif

namespace wuwa_tfr {

using DeviceIdentity = std::uintptr_t;

#ifdef _WIN32
inline DeviceIdentity DeviceKey(reshade::api::device* value) noexcept {
  return reinterpret_cast<DeviceIdentity>(value);
}

extern DeviceActivityState<DeviceIdentity> g_device_activity;
extern bool g_target_process;
extern std::filesystem::path g_addon_directory;

void Log(reshade::log::level level, const std::string& message);
std::filesystem::path ConfigPath();
bool ConfigFlag(const wchar_t* section, const wchar_t* key, bool fallback);
void SaveConfigFlag(const wchar_t* section, const wchar_t* key, bool value);
int ConfigInt(const wchar_t* section, const wchar_t* key, int fallback);
void SaveConfigInt(const wchar_t* section, const wchar_t* key, int value);
std::filesystem::path ConfigPathValue(
    const wchar_t* section, const wchar_t* key,
    const wchar_t* fallback_raw = L"");

// 向后兼容旧三参/两参签名
inline bool ConfigFlag(const wchar_t* key, bool fallback) {
  return ConfigFlag(L"General", key, fallback);
}
inline void SaveConfigFlag(const wchar_t* key, bool value) {
  SaveConfigFlag(L"General", key, value);
}
#endif

}  // namespace wuwa_tfr
