# SPDX-License-Identifier: GPL-3.0-only
# Copyright (C) 2026 WuWaClearView (derived from WuwaTFR)

cmake_minimum_required(VERSION 3.20)
project(WuWaClearView LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

find_package(Threads REQUIRED)

set(WUWA_CLEARVIEW_VERSION "1.2.0-cv")
set(WUWA_CLEARVIEW_BUILD_COMMIT "local")
find_package(Git QUIET)
if(GIT_FOUND)
  execute_process(
    COMMAND "${GIT_EXECUTABLE}" rev-parse --short=12 HEAD
    WORKING_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}"
    RESULT_VARIABLE GIT_COMMIT_RES
    OUTPUT_VARIABLE GIT_COMMIT_OUT
    ERROR_QUIET
    OUTPUT_STRIP_TRAILING_WHITESPACE)
  if(GIT_COMMIT_RES EQUAL 0 AND GIT_COMMIT_OUT MATCHES "^[0-9A-Fa-f]+$")
    set(WUWA_CLEARVIEW_BUILD_COMMIT "${GIT_COMMIT_OUT}")
  endif()
endif()

# ---- 核心与创新模块单元测试 ----

add_executable(disk_shader_cache_tests
  tests/test_disk_shader_cache.cpp
  src/clearview/disk_shader_cache.cpp)
target_include_directories(disk_shader_cache_tests PRIVATE src)

add_executable(hotkey_and_photo_mode_tests
  tests/test_hotkey_and_photo_mode.cpp
  src/clearview/hotkey_controller.cpp)
target_include_directories(hotkey_and_photo_mode_tests PRIVATE src)

add_executable(menu_scene_detector_tests
  tests/test_menu_scene_detector.cpp
  src/clearview/menu_scene_detector.cpp)
target_include_directories(menu_scene_detector_tests PRIVATE src)

add_executable(pipeline_generation_state_tests tests/test_pipeline_generation_state.cpp)
target_include_directories(pipeline_generation_state_tests PRIVATE src)
target_link_libraries(pipeline_generation_state_tests PRIVATE Threads::Threads)

add_executable(dxc_validation_policy_tests tests/test_dxc_validation_policy.cpp)
target_include_directories(dxc_validation_policy_tests PRIVATE src)

add_executable(shader_preparation_outcome_tests tests/test_shader_preparation_outcome.cpp)
target_include_directories(shader_preparation_outcome_tests PRIVATE src)

add_executable(device_activity_state_tests tests/test_device_activity_state.cpp)
target_include_directories(device_activity_state_tests PRIVATE src)
target_link_libraries(device_activity_state_tests PRIVATE Threads::Threads)

add_executable(dxil_ir_lexer_tests
  tests/test_dxil_ir_lexer.cpp
  src/dxil_ir_lexer.cpp)
target_include_directories(dxil_ir_lexer_tests PRIVATE src)

add_executable(fade_primitive_detector_tests
  tests/test_fade_primitive_detector.cpp
  src/fade_primitive_detector.cpp
  src/pre_fade_fmin_analysis.cpp
  src/target_dither_bypass.cpp
  src/dxil_ir_lexer.cpp)
target_include_directories(fade_primitive_detector_tests PRIVATE src)

add_executable(pre_fade_fmin_analysis_tests
  tests/test_pre_fade_fmin_analysis.cpp
  src/pre_fade_fmin_analysis.cpp
  src/target_dither_bypass.cpp
  src/fade_primitive_detector.cpp
  src/dxil_ir_lexer.cpp)
target_include_directories(pre_fade_fmin_analysis_tests PRIVATE src)

add_executable(target_dither_bypass_tests
  tests/test_target_dither_bypass.cpp
  src/target_dither_bypass.cpp
  src/pre_fade_fmin_analysis.cpp
  src/fade_primitive_detector.cpp
  src/dxil_ir_lexer.cpp)
target_include_directories(target_dither_bypass_tests PRIVATE src)

add_executable(single_flight_cache_tests tests/test_single_flight_cache.cpp)
target_include_directories(single_flight_cache_tests PRIVATE src)
target_link_libraries(single_flight_cache_tests PRIVATE Threads::Threads)

add_executable(uid_hide_matcher_tests
  tests/test_uid_hide_matcher.cpp
  src/uid_hide_matcher.cpp)
target_include_directories(uid_hide_matcher_tests PRIVATE src)

add_executable(uid_hide_state_tests tests/test_uid_hide_state.cpp)
target_include_directories(uid_hide_state_tests PRIVATE src)
target_link_libraries(uid_hide_state_tests PRIVATE Threads::Threads)

add_executable(indexed_buffer_bounds_tests tests/test_indexed_buffer_bounds.cpp)
target_include_directories(indexed_buffer_bounds_tests PRIVATE src)

add_executable(underwater_distortion_matcher_tests
  tests/test_underwater_distortion_matcher.cpp
  src/underwater_distortion_matcher.cpp)
target_include_directories(underwater_distortion_matcher_tests PRIVATE src)

add_executable(underwater_distortion_state_tests
  tests/test_underwater_distortion_state.cpp)
target_include_directories(underwater_distortion_state_tests PRIVATE src)
target_link_libraries(underwater_distortion_state_tests PRIVATE Threads::Threads)

enable_testing()
add_test(NAME disk_shader_cache_tests COMMAND disk_shader_cache_tests)
add_test(NAME hotkey_and_photo_mode_tests COMMAND hotkey_and_photo_mode_tests)
add_test(NAME menu_scene_detector_tests COMMAND menu_scene_detector_tests)
add_test(NAME pipeline_generation_state_tests COMMAND pipeline_generation_state_tests)
add_test(NAME dxc_validation_policy_tests COMMAND dxc_validation_policy_tests)
add_test(NAME shader_preparation_outcome_tests COMMAND shader_preparation_outcome_tests)
add_test(NAME device_activity_state_tests COMMAND device_activity_state_tests)
add_test(NAME dxil_ir_lexer_tests COMMAND dxil_ir_lexer_tests)
add_test(NAME fade_primitive_detector_tests COMMAND fade_primitive_detector_tests)
add_test(NAME pre_fade_fmin_analysis_tests COMMAND pre_fade_fmin_analysis_tests)
add_test(NAME target_dither_bypass_tests COMMAND target_dither_bypass_tests)
add_test(NAME single_flight_cache_tests COMMAND single_flight_cache_tests)
add_test(NAME uid_hide_matcher_tests COMMAND uid_hide_matcher_tests)
add_test(NAME uid_hide_state_tests COMMAND uid_hide_state_tests)
add_test(NAME indexed_buffer_bounds_tests COMMAND indexed_buffer_bounds_tests)
add_test(NAME underwater_distortion_matcher_tests COMMAND underwater_distortion_matcher_tests)
add_test(NAME underwater_distortion_state_tests COMMAND underwater_distortion_state_tests)

# ---- Windows ReShade x64 Add-on (.addon64) ----

if(WIN32)
  set(RESHADE_INCLUDE_DIR "" CACHE PATH "Directory containing reshade.hpp")
  set(DXC_INCLUDE_DIR "" CACHE PATH "Directory containing dxc/dxcapi.h")
  set(IMGUI_INCLUDE_DIR "" CACHE PATH "Directory containing imgui.h")
  set(DXC_RUNTIME_DIR "" CACHE PATH "Directory containing x64 dxcompiler.dll and dxil.dll")

  if(RESHADE_INCLUDE_DIR AND DXC_INCLUDE_DIR AND IMGUI_INCLUDE_DIR)
    add_library(WuWaClearView MODULE
      src/addon.cpp
      src/dxc_bridge.cpp
      src/dxil_ir_lexer.cpp
      src/fade_primitive_detector.cpp
      src/pixel_shader_identity.cpp
      src/pre_fade_fmin_analysis.cpp
      src/target_dither_bypass.cpp
      src/uid_hide_matcher.cpp
      src/uid_hide_runtime.cpp
      src/underwater_distortion_matcher.cpp
      src/underwater_distortion_runtime.cpp
      src/clearview/disk_shader_cache.cpp
      src/clearview/hotkey_controller.cpp
      src/clearview/menu_scene_detector.cpp
      src/clearview/clearview_fade_runtime.cpp
      src/clearview/clearview_module.cpp)

    target_include_directories(WuWaClearView PRIVATE
      src
      "${RESHADE_INCLUDE_DIR}"
      "${DXC_INCLUDE_DIR}"
      "${IMGUI_INCLUDE_DIR}")

    target_compile_definitions(WuWaClearView PRIVATE
      WIN32_LEAN_AND_MEAN
      NOMINMAX
      WUWA_CLEARVIEW_VERSION=\"${WUWA_CLEARVIEW_VERSION}\"
      WUWA_CLEARVIEW_BUILD_COMMIT=\"${WUWA_CLEARVIEW_BUILD_COMMIT}\")

    if(MSVC)
      target_compile_options(WuWaClearView PRIVATE /utf-8 /Gy /Gw)
      target_link_options(WuWaClearView PRIVATE /OPT:REF /OPT:ICF)
    endif()

    target_link_libraries(WuWaClearView PRIVATE Psapi)
    set_target_properties(WuWaClearView PROPERTIES
      PREFIX ""
      SUFFIX ".addon64"
      OUTPUT_NAME "WuWaClearView")

    if(DXC_RUNTIME_DIR)
      add_executable(complete_dxil_validation_tests
        tests/test_complete_dxil_validation.cpp
        src/dxc_bridge.cpp
        src/fade_primitive_detector.cpp
        src/pre_fade_fmin_analysis.cpp
        src/target_dither_bypass.cpp
        src/dxil_ir_lexer.cpp)
      target_include_directories(complete_dxil_validation_tests PRIVATE src "${DXC_INCLUDE_DIR}")
      add_custom_command(TARGET complete_dxil_validation_tests POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E copy_if_different
          "${DXC_RUNTIME_DIR}/dxcompiler.dll"
          "$<TARGET_FILE_DIR:complete_dxil_validation_tests>/WuWaClearView.dxcompiler.dll"
        COMMAND ${CMAKE_COMMAND} -E copy_if_different
          "${DXC_RUNTIME_DIR}/dxil.dll"
          "$<TARGET_FILE_DIR:complete_dxil_validation_tests>/dxil.dll")
      add_test(NAME complete_dxil_validation_tests
        COMMAND complete_dxil_validation_tests
          "${CMAKE_SOURCE_DIR}/tests/fixtures/fade_primitive_validation.ll")

      add_executable(multi_tier_patch_tests
        tests/test_multi_tier_patch.cpp
        src/dxc_bridge.cpp
        src/fade_primitive_detector.cpp
        src/pre_fade_fmin_analysis.cpp
        src/target_dither_bypass.cpp
        src/dxil_ir_lexer.cpp)
      target_include_directories(multi_tier_patch_tests PRIVATE src "${DXC_INCLUDE_DIR}")
      add_custom_command(TARGET multi_tier_patch_tests POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E copy_if_different
          "${DXC_RUNTIME_DIR}/dxcompiler.dll"
          "$<TARGET_FILE_DIR:multi_tier_patch_tests>/WuWaClearView.dxcompiler.dll"
        COMMAND ${CMAKE_COMMAND} -E copy_if_different
          "${DXC_RUNTIME_DIR}/dxil.dll"
          "$<TARGET_FILE_DIR:multi_tier_patch_tests>/dxil.dll")
      add_test(NAME multi_tier_patch_tests
        COMMAND multi_tier_patch_tests
          "${CMAKE_SOURCE_DIR}/tests/fixtures/fade_primitive_validation.ll")
    endif()
  endif()
endif()

get_property(registered_tests DIRECTORY PROPERTY TESTS)
add_custom_target(clearview_tests)
add_dependencies(clearview_tests ${registered_tests})
