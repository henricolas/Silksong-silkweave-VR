cmake_minimum_required(VERSION 3.20)
project(SilksongVRNative CXX)

# Compilar (x64):
#   cmake -S native -B native/build -A x64 -DOPENXR_DIR="<carpeta del loader de OpenXR>"
#   cmake --build native/build --config Release
# El DLL y openxr_loader.dll quedan en build/, junto a SilksongVR.dll.

set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded")
set(CMAKE_CXX_STANDARD 17)
set(OPENXR_DIR "${CMAKE_SOURCE_DIR}/../external/openxr_loader_1.1.65" CACHE PATH "Carpeta del loader de OpenXR de Khronos")

if(NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
  message(FATAL_ERROR "Silksong es de 64 bits: configura con -A x64")
endif()

add_library(SilksongVRNative SHARED SilksongVRNative.cpp)
target_include_directories(SilksongVRNative PRIVATE ${OPENXR_DIR}/include)
target_compile_definitions(SilksongVRNative PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN)
target_link_libraries(SilksongVRNative PRIVATE d3d11 dxgi advapi32)

set(OUT_DIR "${CMAKE_SOURCE_DIR}/../build")
set_target_properties(SilksongVRNative PROPERTIES
    RUNTIME_OUTPUT_DIRECTORY_RELEASE "${OUT_DIR}"
    RUNTIME_OUTPUT_DIRECTORY_RELWITHDEBINFO "${OUT_DIR}"
    RUNTIME_OUTPUT_DIRECTORY_DEBUG "${OUT_DIR}")
add_custom_command(TARGET SilksongVRNative POST_BUILD COMMAND ${CMAKE_COMMAND} -E copy_if_different
    "${OPENXR_DIR}/x64/bin/openxr_loader.dll" "${OUT_DIR}/openxr_loader.dll")
