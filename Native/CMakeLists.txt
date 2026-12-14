cmake_minimum_required(VERSION 3.24)
project(GP200EditorNative LANGUAGES C CXX)
if(NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
  message(FATAL_ERROR "A 64-bit build is required")
endif()
if(WIN32 AND NOT MSVC)
  message(FATAL_ERROR "On Windows, MSVC is required")
endif()
if(NOT WIN32 AND NOT APPLE)
  message(FATAL_ERROR "Only Windows (MSVC x64) and macOS (clang) are supported")
endif()
if(WIN32)
  set(GP_WIN_DEFS WIN32_LEAN_AND_MEAN NOMINMAX)
  set(GP_WIN_UNICODE UNICODE _UNICODE)
else()
  set(GP_WIN_DEFS)
  set(GP_WIN_UNICODE)
endif()
if(MSVC)
  set(GP_OPT_NAM /W3 /WX- /permissive- /EHsc /utf-8 /fp:precise)
  set(GP_OPT_R8BASE /W0 /WX- /permissive- /EHsc /utf-8 /fp:precise)
  set(GP_OPT_WORKER /O2 /EHsc /utf-8 /fp:precise /WX-)
  set(GP_OPT_DLL /O2 /EHsc /fp:precise)
else()
  set(GP_OPT_NAM -O2 $<$<COMPILE_LANGUAGE:CXX>:-std=c++20> -w)
  set(GP_OPT_R8BASE -O2 $<$<COMPILE_LANGUAGE:CXX>:-std=c++20> -w)
  set(GP_OPT_WORKER -O2 $<$<COMPILE_LANGUAGE:CXX>:-std=c++20>)
  set(GP_OPT_DLL -O2 $<$<COMPILE_LANGUAGE:CXX>:-std=c++20> -w)
endif()

# Keep NAMCore's translation-unit parser registrations in the executable.
file(GLOB_RECURSE NAM_SOURCES CONFIGURE_DEPENDS "vendor/namcore/NAM/*.cpp")
add_library(ntc_namcore OBJECT ${NAM_SOURCES})
target_compile_features(ntc_namcore PUBLIC cxx_std_20)
target_include_directories(ntc_namcore PUBLIC
  vendor/namcore vendor/namcore/Dependencies/eigen
  vendor/namcore/Dependencies/nlohmann vendor/namcore/Dependencies/AudioDSPTools)
target_compile_definitions(ntc_namcore PRIVATE ${GP_WIN_DEFS} NAM_ENABLE_A2_FAST NAM_SAMPLE_FLOAT)
target_compile_options(ntc_namcore PRIVATE ${GP_OPT_NAM})

set(GP_R8BRAIN_DIR ${CMAKE_CURRENT_SOURCE_DIR}/vendor/r8brain)
if(NOT MSVC)
  # clang rejects a template parameter that shadows an outer one (r8bbase.h, alignptr).
  # vendor/ stays untouched: a patched copy is made in the build directory.
  set(GP_R8BRAIN_DIR ${CMAKE_BINARY_DIR}/r8brain-patched)
  file(COPY vendor/r8brain/ DESTINATION ${GP_R8BRAIN_DIR})
  file(READ ${GP_R8BRAIN_DIR}/r8bbase.h GP_R8BBASE)
  string(REPLACE "template< class T >\n\tinline T alignptr( const T ptr, const uintptr_t align )\n\t{\n\t\treturn( (T) ("
                 "template< class TP >\n\tinline TP alignptr( const TP ptr, const uintptr_t align )\n\t{\n\t\treturn( (TP) ("
                 GP_R8BBASE_PATCHED "${GP_R8BBASE}")
  if(GP_R8BBASE_PATCHED STREQUAL GP_R8BBASE)
    message(FATAL_ERROR "r8bbase.h patch did not apply")
  endif()
  file(WRITE ${GP_R8BRAIN_DIR}/r8bbase.h "${GP_R8BBASE_PATCHED}")
endif()
add_library(ntc_r8brain_base OBJECT ${GP_R8BRAIN_DIR}/r8bbase.cpp)
target_include_directories(ntc_r8brain_base PRIVATE ${GP_R8BRAIN_DIR})
target_compile_options(ntc_r8brain_base PRIVATE ${GP_OPT_R8BASE})

add_executable(GP200ConversionWorker
  Converter/worker.cpp
  Converter/upstream/src/native_converter.cpp
  Converter/upstream/src/common.cpp
  Converter/upstream/src/stimulus.cpp
  Converter/upstream/src/corrective_ir.cpp
  Converter/upstream/src/clo_refiner.cpp
  vendor/ooura-soxr/fft4g.c
  $<TARGET_OBJECTS:ntc_r8brain_base>)
target_compile_features(GP200ConversionWorker PRIVATE cxx_std_20)
target_include_directories(GP200ConversionWorker PRIVATE Converter/upstream/src ${GP_R8BRAIN_DIR} vendor/ooura-soxr)
target_link_libraries(GP200ConversionWorker PRIVATE ntc_namcore)
target_compile_definitions(GP200ConversionWorker PRIVATE ${GP_WIN_DEFS} ${GP_WIN_UNICODE} NAM_SAMPLE_FLOAT)
target_compile_options(GP200ConversionWorker PRIVATE ${GP_OPT_WORKER})

add_library(r8brain-gp200 SHARED IR/native-ir/LegacyResampler.cpp IR/reference-r8brain-2017/r8bbase.cpp)
target_compile_features(r8brain-gp200 PRIVATE cxx_std_20)
target_compile_definitions(r8brain-gp200 PRIVATE ${GP_WIN_DEFS})
target_compile_options(r8brain-gp200 PRIVATE ${GP_OPT_DLL})

if(WIN32)
  foreach(target ntc_namcore ntc_r8brain_base GP200ConversionWorker r8brain-gp200)
    set_property(TARGET ${target} PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
  endforeach()
endif()
