// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 WuWaClearView

#include "clearview/fade_mode.hpp"
#include "dxc_bridge.hpp"
#include "fade_primitive_detector.hpp"
#include "target_dither_bypass.hpp"
#include "test_check.hpp"

#include <Windows.h>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <sstream>
#include <string>
#include <vector>

namespace {

std::filesystem::path ExecutableDirectory() {
  wchar_t path[MAX_PATH]{};
  const DWORD len = GetModuleFileNameW(nullptr, path, MAX_PATH);
  return len > 0 ? std::filesystem::path(path, path + len).parent_path()
                 : std::filesystem::path{};
}

std::string ReadFile(const std::filesystem::path& path) {
  std::ifstream in(path, std::ios::binary);
  std::ostringstream ss;
  ss << in.rdbuf();
  return ss.str();
}

}  // namespace

int main(int argc, char** argv) {
  CHECK(argc == 2);
  const std::string original_ir = ReadFile(argv[1]);
  CHECK(!original_ir.empty());

  const auto diag = wuwa_tfr::AnalyzeFadePrimitiveV1(original_ir);
  CHECK(!diag.incomplete);
  CHECK(diag.instances.size() == 1);

  wuwa_tfr::DxcBridge dxc(ExecutableDirectory());
  CHECK(dxc.available());
  CHECK(dxc.assembly_available());

  // 1. 验证完全实心模式 (1.000000e+00) 通过 IR 改写 + DXC 汇编 + DXIL 签名校验
  {
    const auto patched =
        wuwa_tfr::PatchAllVerifiedFadePrimitiveInstancesPreFadeOperand(
            original_ir, diag,
            wuwa_tfr::clearview::RewriteLiteralForMode(
                wuwa_tfr::clearview::AntiFadeMode::FullSolid));
    CHECK(patched.success);
    std::vector<std::uint8_t> bytecode;
    std::string error;
    wuwa_tfr::DxilAssemblyValidationOutput out;
    const bool ok = dxc.AssembleAndValidate(patched.llvm_ir, bytecode, error, out);
    if (!ok) std::cerr << "FullSolid DXIL validation failed: " << error << "\n";
    CHECK(ok);
    CHECK(out.assembly_succeeded);
    CHECK(out.validation_succeeded);
    CHECK(!bytecode.empty());
  }

  // 2. 验证柔和防穿模模式 (5.000000e-01) 通过 IR 改写 + DXC 汇编 + DXIL 签名校验
  {
    const auto patched =
        wuwa_tfr::PatchAllVerifiedFadePrimitiveInstancesPreFadeOperand(
            original_ir, diag,
            wuwa_tfr::clearview::RewriteLiteralForMode(
                wuwa_tfr::clearview::AntiFadeMode::SoftAntiClip));
    CHECK(patched.success);
    std::vector<std::uint8_t> bytecode;
    std::string error;
    wuwa_tfr::DxilAssemblyValidationOutput out;
    const bool ok = dxc.AssembleAndValidate(patched.llvm_ir, bytecode, error, out);
    if (!ok) std::cerr << "SoftAntiClip DXIL validation failed: " << error << "\n";
    CHECK(ok);
    CHECK(out.assembly_succeeded);
    CHECK(out.validation_succeeded);
    CHECK(!bytecode.empty());
  }

  // 3. 验证「零值隐藏保护」模式 (fcmp ogt 0.0 + select) 在 FullSolid (1.0) 下通过 DXC 签名校验
  {
    const auto patched =
        wuwa_tfr::PatchAllVerifiedFadePrimitiveInstancesPreFadeOperand(
            original_ir, diag,
            wuwa_tfr::clearview::RewriteLiteralForMode(
                wuwa_tfr::clearview::AntiFadeMode::FullSolid),
            true);
    CHECK(patched.success);
    CHECK(patched.llvm_ir.find("%wwcv_nz_0 = fcmp fast ogt float") !=
          std::string::npos);
    CHECK(patched.llvm_ir.find("%wwcv_ef_0 = select i1 %wwcv_nz_0") !=
          std::string::npos);
    std::vector<std::uint8_t> bytecode;
    std::string error;
    wuwa_tfr::DxilAssemblyValidationOutput out;
    const bool ok = dxc.AssembleAndValidate(patched.llvm_ir, bytecode, error, out);
    if (!ok) std::cerr << "ZeroHide FullSolid DXIL validation failed: " << error << "\n";
    CHECK(ok);
    CHECK(out.assembly_succeeded);
    CHECK(out.validation_succeeded);
    CHECK(!bytecode.empty());
  }

  // 4. 验证「零值隐藏保护」模式在 SoftAntiClip (0.5) 下通过 DXC 签名校验
  {
    const auto patched =
        wuwa_tfr::PatchAllVerifiedFadePrimitiveInstancesPreFadeOperand(
            original_ir, diag,
            wuwa_tfr::clearview::RewriteLiteralForMode(
                wuwa_tfr::clearview::AntiFadeMode::SoftAntiClip),
            true);
    CHECK(patched.success);
    std::vector<std::uint8_t> bytecode;
    std::string error;
    wuwa_tfr::DxilAssemblyValidationOutput out;
    const bool ok = dxc.AssembleAndValidate(patched.llvm_ir, bytecode, error, out);
    if (!ok) std::cerr << "ZeroHide SoftAntiClip DXIL validation failed: " << error << "\n";
    CHECK(ok);
    CHECK(out.assembly_succeeded);
    CHECK(out.validation_succeeded);
    CHECK(!bytecode.empty());
  }

  return 0;
}
