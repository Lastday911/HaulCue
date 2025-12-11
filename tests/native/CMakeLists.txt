add_executable(HaulCue.Native.ToolchainSmoke
  toolchain_smoke.cpp
)

target_compile_features(HaulCue.Native.ToolchainSmoke PRIVATE cxx_std_20)
set_target_properties(HaulCue.Native.ToolchainSmoke PROPERTIES
  CXX_EXTENSIONS OFF
)

target_compile_options(HaulCue.Native.ToolchainSmoke PRIVATE
  /Brepro
  /permissive-
  /W4
  /WX
  /Zc:__cplusplus
)
target_link_options(HaulCue.Native.ToolchainSmoke PRIVATE /Brepro /WX)

add_test(
  NAME HaulCue.Native.ToolchainSmoke
  COMMAND HaulCue.Native.ToolchainSmoke
)
set_tests_properties(HaulCue.Native.ToolchainSmoke PROPERTIES
  LABELS "native;smoke;toolchain"
)

add_executable(HaulCue.Protocol.LayoutTests
  protocol_layout.cpp
)

target_compile_features(HaulCue.Protocol.LayoutTests PRIVATE cxx_std_20)
target_include_directories(HaulCue.Protocol.LayoutTests PRIVATE
  "${PROJECT_SOURCE_DIR}/protocol/include"
)
set_target_properties(HaulCue.Protocol.LayoutTests PROPERTIES
  CXX_EXTENSIONS OFF
)

target_compile_options(HaulCue.Protocol.LayoutTests PRIVATE
  /Brepro
  /permissive-
  /W4
  /WX
  /Zc:__cplusplus
)
target_link_options(HaulCue.Protocol.LayoutTests PRIVATE /Brepro /WX)

add_test(
  NAME HaulCue.Protocol.LayoutTests
  COMMAND HaulCue.Protocol.LayoutTests
)
set_tests_properties(HaulCue.Protocol.LayoutTests PROPERTIES
  LABELS "native;protocol;layout"
)

add_executable(HaulCue.Protocol.FixtureTests
  protocol_fixture_tests.cpp
)

target_compile_features(HaulCue.Protocol.FixtureTests PRIVATE cxx_std_20)
target_include_directories(HaulCue.Protocol.FixtureTests PRIVATE
  "${PROJECT_SOURCE_DIR}/protocol/include"
)
target_compile_definitions(HaulCue.Protocol.FixtureTests PRIVATE
  HAULCUE_PROTOCOL_FIXTURE_DIR="${PROJECT_SOURCE_DIR}/tests/fixtures/protocol"
)
set_target_properties(HaulCue.Protocol.FixtureTests PROPERTIES CXX_EXTENSIONS OFF)
target_compile_options(HaulCue.Protocol.FixtureTests PRIVATE
  /Brepro /permissive- /W4 /WX /Zc:__cplusplus
)
target_link_options(HaulCue.Protocol.FixtureTests PRIVATE /Brepro /WX)
target_link_libraries(HaulCue.Protocol.FixtureTests PRIVATE bcrypt)

add_test(
  NAME HaulCue.Protocol.FixtureTests
  COMMAND HaulCue.Protocol.FixtureTests
)
set_tests_properties(HaulCue.Protocol.FixtureTests PROPERTIES
  LABELS "native;protocol;fixtures"
)

string(SHA256 HAULCUE_PLUGIN_TEST_MAPPING_HASH "${CMAKE_BINARY_DIR}")
string(SUBSTRING "${HAULCUE_PLUGIN_TEST_MAPPING_HASH}" 0 16 HAULCUE_PLUGIN_TEST_MAPPING_SUFFIX)

add_library(HaulCue.Plugin.TestFixture SHARED
  "${PROJECT_SOURCE_DIR}/native/HaulCue.Plugin/src/plugin.cpp"
  "${PROJECT_SOURCE_DIR}/native/HaulCue.Plugin/src/plugin.def"
)
haulcue_configure_plugin(HaulCue.Plugin.TestFixture "haulcue-telemetry")
target_compile_definitions(HaulCue.Plugin.TestFixture PRIVATE
  HAULCUE_TEST_MAPPING_SUFFIX=L\"${HAULCUE_PLUGIN_TEST_MAPPING_SUFFIX}\"
)

add_executable(HaulCue.Plugin.BehaviorTests
  plugin_behavior_tests.cpp
)

target_compile_features(HaulCue.Plugin.BehaviorTests PRIVATE cxx_std_20)
target_include_directories(HaulCue.Plugin.BehaviorTests PRIVATE
  "${PROJECT_SOURCE_DIR}/protocol/include"
  "${PROJECT_SOURCE_DIR}/.third-party/scs-telemetry-sdk/1.14/include"
)
set_target_properties(HaulCue.Plugin.BehaviorTests PROPERTIES CXX_EXTENSIONS OFF)
target_compile_definitions(HaulCue.Plugin.BehaviorTests PRIVATE
  HAULCUE_PLUGIN_DLL="$<TARGET_FILE:HaulCue.Plugin.TestFixture>"
  HAULCUE_PRODUCTION_PLUGIN_DLL="$<TARGET_FILE:HaulCue.Plugin>"
  HAULCUE_TEST_MAPPING_SUFFIX=L\"${HAULCUE_PLUGIN_TEST_MAPPING_SUFFIX}\"
)
target_compile_options(HaulCue.Plugin.BehaviorTests PRIVATE
  /Brepro /permissive- /W4 /WX /Zc:__cplusplus
)
target_link_options(HaulCue.Plugin.BehaviorTests PRIVATE /Brepro /WX)
add_dependencies(
  HaulCue.Plugin.BehaviorTests
  HaulCue.Plugin
  HaulCue.Plugin.TestFixture
)

add_test(
  NAME HaulCue.Plugin.BehaviorTests
  COMMAND HaulCue.Plugin.BehaviorTests
)
set_tests_properties(HaulCue.Plugin.BehaviorTests PROPERTIES
  LABELS "native;plugin;protocol"
  RUN_SERIAL TRUE
)
