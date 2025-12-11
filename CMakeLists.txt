cmake_minimum_required(VERSION 3.31.6)

project(HaulCue VERSION 0.1.0 LANGUAGES CXX)

if(NOT WIN32)
  message(FATAL_ERROR "HaulCue supports Windows builds only.")
endif()

if(NOT MSVC)
  message(FATAL_ERROR "The reference native build requires the MSVC v143 toolset.")
endif()

if(NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
  message(FATAL_ERROR "HaulCue supports x64 builds only.")
endif()

set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

include(CTest)

add_subdirectory(native/HaulCue.Plugin)

if(BUILD_TESTING)
  enable_testing()
  add_subdirectory(tests/native)
endif()
