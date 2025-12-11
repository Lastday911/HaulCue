cmake_minimum_required(VERSION 3.31.6)

project(HaulCue.Plugin LANGUAGES CXX)

if(NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
  message(FATAL_ERROR "HaulCue.Plugin supports x64 builds only.")
endif()

set(HAULCUE_SCS_SDK_ROOT
  "${CMAKE_SOURCE_DIR}/.third-party/scs-telemetry-sdk/1.14"
)
if(NOT EXISTS "${HAULCUE_SCS_SDK_ROOT}/include/scssdk_telemetry.h")
  message(FATAL_ERROR
    "Pinned SCS Telemetry SDK 1.14 is missing. Run scripts/Acquire-ThirdParty.ps1 -Dependency scs-telemetry-sdk."
  )
endif()

function(haulcue_configure_plugin target output_name)
  target_compile_features(${target} PRIVATE cxx_std_20)
  target_include_directories(${target} PRIVATE
    "${CMAKE_SOURCE_DIR}/protocol/include"
    "${CMAKE_SOURCE_DIR}/.third-party/scs-telemetry-sdk/1.14/include"
  )
  set_target_properties(${target} PROPERTIES
    CXX_EXTENSIONS OFF
    MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>"
    OUTPUT_NAME "${output_name}"
  )

  if(MSVC)
    target_compile_options(${target} PRIVATE /Brepro /permissive- /W4 /WX /Zc:__cplusplus)
    target_link_options(${target} PRIVATE /Brepro /WX)
  else()
    target_compile_options(${target} PRIVATE -Wall -Wextra -Wpedantic -Werror)
  endif()

  target_link_libraries(${target} PRIVATE bcrypt)
endfunction()

add_library(HaulCue.Plugin SHARED
  src/plugin.cpp
  src/plugin.def
)
haulcue_configure_plugin(HaulCue.Plugin "haulcue-telemetry")
