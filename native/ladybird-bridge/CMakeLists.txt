cmake_minimum_required(VERSION 3.28)
project(ladybird_bridge LANGUAGES CXX)

set(LADYBIRD_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/../../ladybird" CACHE PATH "Path to ladybird submodule root")
set(LADYBIRD_BUILD "${LADYBIRD_ROOT}/Build/release" CACHE PATH "Path to ladybird release build directory")
set(LADYBIRD_LIB_DIR "${LADYBIRD_BUILD}/lib")
set(LADYBIRD_BIN_DIR "${LADYBIRD_BUILD}/bin")
set(LADYBIRD_VCPKG_INCLUDE "${LADYBIRD_BUILD}/vcpkg_installed/x64-windows/include")

add_library(ladybird_bridge SHARED
    ladybird_bridge.cpp
    ladybird_bridge.h
)

target_compile_definitions(ladybird_bridge PRIVATE
    LADYBIRD_BRIDGE_EXPORTS
    WIN32
    _WINDOWS
    NOMINMAX
    WIN32_LEAN_AND_MEAN
    WINVER=0x0A00
    _WIN32_WINNT=0x0A00
    _CRT_SECURE_NO_WARNINGS
    _CRT_NONSTDC_NO_WARNINGS
    _USE_MATH_DEFINES
    USE_DIRECTX=1
    ENABLE_COMPILETIME_FORMAT_CHECK
    LADYBIRD_HAS_UPDATE_CHECK
    NDEBUG
)

target_include_directories(ladybird_bridge PRIVATE
    "${LADYBIRD_ROOT}"
    "${LADYBIRD_ROOT}/Libraries"
    "${LADYBIRD_ROOT}/Services"
    "${LADYBIRD_BUILD}"
    "${LADYBIRD_BUILD}/Libraries"
    "${LADYBIRD_BUILD}/Services"
    "${LADYBIRD_VCPKG_INCLUDE}"
)

target_compile_options(ladybird_bridge PRIVATE
    -clang:-std=c++23
    /O2
    /EHsc
    /Zc:inline
    /Zc:dllexportInlines-
    -Wno-unknown-warning-option
    -Wno-unused-command-line-argument
    -Wno-user-defined-literals
    -Wno-c23-extensions
    -Wno-reserved-identifier
    -Wno-microsoft-unqualified-friend
    -Wno-unqualified-std-cast-call
)

target_link_directories(ladybird_bridge PRIVATE "${LADYBIRD_LIB_DIR}")
target_link_libraries(ladybird_bridge PRIVATE
    lagom-webview
    lagom-webcommon
    lagom-gfx
    lagom-core
    lagom-url
    lagom-ipc
    lagom-ak
)

add_executable(ladybird_bridge_smoke
    smoke_test.cpp
)
target_compile_options(ladybird_bridge_smoke PRIVATE -clang:-std=c++23 /O2 /EHsc)
target_link_libraries(ladybird_bridge_smoke PRIVATE ladybird_bridge)
