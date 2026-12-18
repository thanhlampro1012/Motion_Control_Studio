cmake_minimum_required(VERSION 3.20)
project(motion_worker_native LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

if(NOT DEFINED ONNXRUNTIME_DIR OR "${ONNXRUNTIME_DIR}" STREQUAL "")
    if(DEFINED ENV{ONNXRUNTIME_DIR})
        set(ONNXRUNTIME_DIR "$ENV{ONNXRUNTIME_DIR}")
    else()
        message(FATAL_ERROR "ONNXRUNTIME_DIR must point to extracted onnxruntime-win-x64 directory (containing include/ and lib/).")
    endif()
endif()

set(ORT_INCLUDE_DIR "${ONNXRUNTIME_DIR}/include")
set(ORT_LIB_FILE "${ONNXRUNTIME_DIR}/lib/onnxruntime.lib")
set(ORT_DLL_FILE "${ONNXRUNTIME_DIR}/lib/onnxruntime.dll")

if(NOT EXISTS "${ORT_INCLUDE_DIR}/onnxruntime_cxx_api.h")
    message(FATAL_ERROR "onnxruntime_cxx_api.h not found under ${ORT_INCLUDE_DIR}")
endif()
if(NOT EXISTS "${ORT_LIB_FILE}")
    message(FATAL_ERROR "onnxruntime.lib not found at ${ORT_LIB_FILE}")
endif()

add_executable(motion_worker_native
    src/main.cpp
    src/sha256_cng.cpp
    src/onnx_hand_engine.cpp
    src/camera_mf.cpp
)

target_include_directories(motion_worker_native PRIVATE
    "${CMAKE_CURRENT_SOURCE_DIR}/src"
    "${ORT_INCLUDE_DIR}"
)

target_compile_definitions(motion_worker_native PRIVATE
    UNICODE
    _UNICODE
    WIN32_LEAN_AND_MEAN
    NOMINMAX
    _CRT_SECURE_NO_WARNINGS
)

if(MSVC)
    target_compile_options(motion_worker_native PRIVATE /W3 /EHsc /utf-8 /O2)
endif()

target_link_libraries(motion_worker_native PRIVATE
    "${ORT_LIB_FILE}"
    mfplat.lib
    mfreadwrite.lib
    mfuuid.lib
    mf.lib
    ole32.lib
    bcrypt.lib
    shlwapi.lib
)

add_custom_command(TARGET motion_worker_native POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_if_different
        "${ORT_DLL_FILE}"
        "$<TARGET_FILE_DIR:motion_worker_native>/onnxruntime.dll"
    COMMENT "Copying onnxruntime.dll alongside motion_worker_native.exe"
)
