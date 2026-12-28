#include <array>
#include <cmath>
#include <cstdint>
#include <limits>
#include <cstring>
#include <iostream>
#include <stdexcept>
#include <string>
#include <string_view>

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <Windows.h>

#include <common/scssdk_telemetry_common_channels.h>
#include <common/scssdk_telemetry_common_configs.h>
#include <common/scssdk_telemetry_common_gameplay_events.h>
#include <common/scssdk_telemetry_job_common_channels.h>
#include <common/scssdk_telemetry_trailer_common_channels.h>
#include <common/scssdk_telemetry_truck_common_channels.h>
#include <eurotrucks2/scssdk_eut2.h>
#include <eurotrucks2/scssdk_telemetry_eut2.h>
#include <haulcue/telemetry_v1.hpp>
#include <scssdk_telemetry.h>

namespace
{
using namespace haulcue::protocol::v1;

struct registrations final
{
    struct channel final
    {
        std::string_view name{};
        scs_u32_t index{};
        scs_value_type_t type{};
        scs_telemetry_channel_callback_t callback{};
        scs_context_t context{};
    };

    std::array<scs_telemetry_event_callback_t, 7> events{};
    std::array<channel, 128> channels{};
    std::size_t channel_count{};
    scs_telemetry_channel_callback_t speed{};
    scs_context_t speed_context{};
    int log_calls{};
    bool channel_contract_valid{true};
    bool reject_world_channels{};
};

registrations registered{};

constexpr wchar_t test_mapping_name[] =
    L"Local\\HaulCue.Tests.PluginBehavior." HAULCUE_TEST_MAPPING_SUFFIX;

using telemetry_init_t = scs_result_t(SCSAPIFUNC*)(
    scs_u32_t,
    const scs_telemetry_init_params_t*);
using telemetry_shutdown_t = void(SCSAPIFUNC*)();

class plugin_library final
{
public:
    explicit plugin_library(const char* const path)
        : module_{LoadLibraryA(path)},
          initialize_{module_ == nullptr
              ? nullptr
              : reinterpret_cast<telemetry_init_t>(GetProcAddress(module_, "scs_telemetry_init"))},
          shutdown_{module_ == nullptr
              ? nullptr
              : reinterpret_cast<telemetry_shutdown_t>(GetProcAddress(module_, "scs_telemetry_shutdown"))}
    {
        if (module_ == nullptr) throw std::runtime_error{"plugin DLL did not load"};
        if (initialize_ == nullptr) throw std::runtime_error{"scs_telemetry_init export missing"};
        if (shutdown_ == nullptr) throw std::runtime_error{"scs_telemetry_shutdown export missing"};
    }

    plugin_library(const plugin_library&) = delete;
    plugin_library& operator=(const plugin_library&) = delete;

    ~plugin_library()
    {
        if (initialized_) shutdown_();
        if (module_ != nullptr) FreeLibrary(module_);
    }

    [[nodiscard]] scs_result_t initialize(
        const scs_u32_t version,
        const scs_telemetry_init_params_t* const params)
    {
        const auto result = initialize_(version, params);
        initialized_ = result == SCS_RESULT_ok;
        return result;
    }

    void shutdown()
    {
        if (!initialized_) return;
        shutdown_();
        initialized_ = false;
    }

private:
    HMODULE module_{};
    telemetry_init_t initialize_{};
    telemetry_shutdown_t shutdown_{};
    bool initialized_{};
};

void require(const bool condition, const char* const message)
{
    if (!condition) throw std::runtime_error{message};
}

SCSAPI_VOID fake_log(const scs_log_type_t, const scs_string_t)
{
    ++registered.log_calls;
}

SCSAPI_RESULT register_event(
    const scs_event_t event,
    const scs_telemetry_event_callback_t callback,
    const scs_context_t)
{
    if (event >= registered.events.size()) return SCS_RESULT_invalid_parameter;
    registered.events[event] = callback;
    return SCS_RESULT_ok;
}

SCSAPI_RESULT unregister_event(const scs_event_t)
{
    return SCS_RESULT_ok;
}

SCSAPI_RESULT register_channel(
    const scs_string_t name,
    const scs_u32_t index,
    const scs_value_type_t type,
    const scs_u32_t flags,
    const scs_telemetry_channel_callback_t callback,
    const scs_context_t context)
{
    if (name == nullptr || callback == nullptr
        || flags != (SCS_TELEMETRY_CHANNEL_FLAG_each_frame | SCS_TELEMETRY_CHANNEL_FLAG_no_value))
    {
        registered.channel_contract_valid = false;
        return SCS_RESULT_invalid_parameter;
    }
    if (std::string_view{name}.starts_with("trailer.") && index != SCS_U32_NIL)
    {
        registered.channel_contract_valid = false;
        return SCS_RESULT_invalid_parameter;
    }
    if (registered.reject_world_channels
        && (std::string_view{name} == SCS_TELEMETRY_TRUCK_CHANNEL_world_placement
            || std::string_view{name} == SCS_TELEMETRY_CHANNEL_next_rest_stop))
        return SCS_RESULT_not_found;
    registrations::channel* slot{};
    for (std::size_t existing = 0; existing < registered.channel_count; ++existing)
    {
        auto& candidate = registered.channels[existing];
        if (candidate.name == name && candidate.index == index && candidate.type == type)
        {
            slot = &candidate;
            break;
        }
    }
    if (slot == nullptr)
    {
        if (registered.channel_count >= registered.channels.size()) return SCS_RESULT_generic_error;
        slot = &registered.channels[registered.channel_count++];
    }
    *slot = {name, index, type, callback, context};
    if (std::string_view{name} == SCS_TELEMETRY_TRUCK_CHANNEL_speed && index == SCS_U32_NIL)
    {
        registered.speed = callback;
        registered.speed_context = context;
    }
    return SCS_RESULT_ok;
}

SCSAPI_RESULT unregister_channel(const scs_string_t, const scs_u32_t, const scs_value_type_t)
{
    return SCS_RESULT_ok;
}

[[nodiscard]] const registrations::channel& find_channel(
    const std::string_view name,
    const scs_u32_t index = SCS_U32_NIL)
{
    for (std::size_t current = 0; current < registered.channel_count; ++current)
    {
        const auto& channel = registered.channels[current];
        if (channel.name == name && channel.index == index) return channel;
    }
    throw std::runtime_error{"registered channel missing"};
}

void send_channel(
    const std::string_view name,
    const scs_value_t& value,
    const scs_u32_t index = SCS_U32_NIL)
{
    const auto& channel = find_channel(name, index);
    channel.callback(channel.name.data(), index, &value, channel.context);
}

[[nodiscard]] std::string indexed_trailer_channel(
    const std::string_view base_name,
    const scs_u32_t index)
{
    constexpr std::string_view prefix{"trailer."};
    require(base_name.starts_with(prefix), "invalid trailer channel base name in test");
    require(index < SCS_TELEMETRY_trailers_count, "invalid trailer index in test");
    return std::string{prefix}
        + static_cast<char>('0' + index)
        + '.'
        + std::string{base_name.substr(prefix.size())};
}

[[nodiscard]] scs_value_t float_value(const float value)
{
    scs_value_t result{};
    result.type = SCS_VALUE_TYPE_float;
    result.value_float.value = value;
    return result;
}

[[nodiscard]] scs_value_t bool_value(const bool value)
{
    scs_value_t result{};
    result.type = SCS_VALUE_TYPE_bool;
    result.value_bool.value = value ? 1 : 0;
    return result;
}

[[nodiscard]] scs_value_t s32_value(const std::int32_t value)
{
    scs_value_t result{};
    result.type = SCS_VALUE_TYPE_s32;
    result.value_s32.value = value;
    return result;
}

[[nodiscard]] scs_value_t u32_value(const std::uint32_t value)
{
    scs_value_t result{};
    result.type = SCS_VALUE_TYPE_u32;
    result.value_u32.value = value;
    return result;
}

[[nodiscard]] scs_value_t fvector_value(const float x, const float y, const float z)
{
    scs_value_t result{};
    result.type = SCS_VALUE_TYPE_fvector;
    result.value_fvector = {x, y, z};
    return result;
}

[[nodiscard]] scs_value_t dplacement_value(
    const double x,
    const double y,
    const double z,
    const float heading,
    const float pitch,
    const float roll)
{
    scs_value_t result{};
    result.type = SCS_VALUE_TYPE_dplacement;
    result.value_dplacement.position = {x, y, z};
    result.value_dplacement.orientation = {heading, pitch, roll};
    return result;
}

[[nodiscard]] scs_named_value_t named_string(const char* const name, const char* const value)
{
    scs_named_value_t result{};
    result.name = name;
    result.index = SCS_U32_NIL;
    result.value.type = SCS_VALUE_TYPE_string;
    result.value.value_string.value = value;
    return result;
}

[[nodiscard]] scs_named_value_t named_float(const char* const name, const float value)
{
    scs_named_value_t result{};
    result.name = name;
    result.index = SCS_U32_NIL;
    result.value = float_value(value);
    return result;
}

[[nodiscard]] scs_named_value_t named_u32(const char* const name, const std::uint32_t value)
{
    scs_named_value_t result{};
    result.name = name;
    result.index = SCS_U32_NIL;
    result.value = u32_value(value);
    return result;
}

[[nodiscard]] scs_named_value_t named_s64(const char* const name, const std::int64_t value)
{
    scs_named_value_t result{};
    result.name = name;
    result.index = SCS_U32_NIL;
    result.value.type = SCS_VALUE_TYPE_s64;
    result.value.value_s64.value = value;
    return result;
}

[[nodiscard]] scs_named_value_t named_s32(const char* const name, const std::int32_t value)
{
    scs_named_value_t result{};
    result.name = name;
    result.index = SCS_U32_NIL;
    result.value = s32_value(value);
    return result;
}

template <typename Utf8Field>
[[nodiscard]] std::string_view read_utf8(const Utf8Field& value)
{
    return {
        reinterpret_cast<const char*>(value.bytes.data()),
        value.byte_length,
    };
}

telemetry_frame copy_frame(const telemetry_frame* const shared)
{
    telemetry_frame copy{};
    for (int attempt = 0; attempt != 10; ++attempt)
    {
        const auto before = shared->header.sequence;
        MemoryBarrier();
        if ((before & 1ULL) != 0) continue;
        std::memcpy(&copy, shared, sizeof(copy));
        MemoryBarrier();
        const auto after = shared->header.sequence;
        if (before == after && (after & 1ULL) == 0) return copy;
    }
    throw std::runtime_error{"could not copy a stable frame"};
}

void run_plugin_behavior()
{
    plugin_library production_plugin{HAULCUE_PRODUCTION_PLUGIN_DLL};
    plugin_library plugin{HAULCUE_PLUGIN_DLL};
    scs_telemetry_init_params_v101_t params{};
    params.common.game_name = "Euro Truck Simulator 2";
    params.common.game_id = SCS_GAME_ID_EUT2;
    params.common.game_version = SCS_TELEMETRY_EUT2_GAME_VERSION_CURRENT;
    params.common.log = fake_log;
    params.register_for_event = register_event;
    params.unregister_from_event = unregister_event;
    params.register_for_channel = register_channel;
    params.unregister_from_channel = unregister_channel;

    require(plugin.initialize(SCS_TELEMETRY_VERSION_CURRENT, &params) == SCS_RESULT_ok, "plugin init failed");
    require(registered.events[SCS_TELEMETRY_EVENT_frame_end] != nullptr, "frame-end callback missing");
    require(registered.events[SCS_TELEMETRY_EVENT_frame_start] != nullptr, "frame-start callback missing");
    require(registered.events[SCS_TELEMETRY_EVENT_paused] != nullptr, "pause callback missing");
    require(registered.events[SCS_TELEMETRY_EVENT_started] != nullptr, "start callback missing");
    require(registered.speed != nullptr, "speed callback missing");
    require(registered.channel_contract_valid, "channel registration violated the SDK contract");
    require(registered.log_calls == 0, "plugin callback path must not log");
    require(
        find_channel(SCS_TELEMETRY_TRAILER_CHANNEL_connected).type == SCS_VALUE_TYPE_bool,
        "legacy connected trailer channel missing");
    require(
        find_channel(SCS_TELEMETRY_TRUCK_CHANNEL_world_placement).type == SCS_VALUE_TYPE_dplacement,
        "world placement channel missing");
    require(
        find_channel(SCS_TELEMETRY_CHANNEL_next_rest_stop).type == SCS_VALUE_TYPE_s32,
        "rest stop channel missing");
    for (scs_u32_t index = 0; index < SCS_TELEMETRY_trailers_count; ++index)
    {
        require(
            find_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_connected, index)).type
                == SCS_VALUE_TYPE_bool,
            "indexed trailer connected channel missing");
        require(
            find_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_cargo_damage, index)).type
                == SCS_VALUE_TYPE_float,
            "indexed trailer cargo-damage channel missing");
        require(
            find_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_wear_body, index)).type
                == SCS_VALUE_TYPE_float,
            "indexed trailer body-wear channel missing");
        require(
            find_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_wear_chassis, index)).type
                == SCS_VALUE_TYPE_float,
            "indexed trailer chassis-wear channel missing");
        require(
            find_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_wear_wheels, index)).type
                == SCS_VALUE_TYPE_float,
            "indexed trailer wheel-wear channel missing");
    }

    const auto mapping = OpenFileMappingW(FILE_MAP_READ, FALSE, test_mapping_name);
    require(mapping != nullptr, "protocol mapping missing");
    const auto view = MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, frame_size);
    require(view != nullptr, "protocol mapping view failed");
    const auto shared = static_cast<const telemetry_frame*>(view);

    const auto initial = copy_frame(shared);
    require(initial.header.magic_bytes == magic, "wrong protocol magic");
    require(initial.header.major == major_version && initial.header.minor == minor_version, "wrong protocol version");
    require(initial.header.writer_session_id != 0, "writer session id missing");
    require(initial.snapshot.prefix.game == static_cast<std::uint16_t>(game_id::euro_truck_simulator_2), "ETS2 game id missing");
    require((initial.header.snapshot_validity_low & static_cast<std::uint64_t>(snapshot_validity::game_identity)) != 0, "game identity not valid");
    require((initial.header.writer_state_flags & static_cast<std::uint64_t>(writer_state::paused)) != 0, "initial pause state missing");
    require((initial.snapshot.prefix.state_low & static_cast<std::uint64_t>(snapshot_state::game_paused)) != 0, "initial snapshot pause state missing");
    require(
        (initial.header.snapshot_validity_low & static_cast<std::uint64_t>(snapshot_validity::state_flags)) == 0,
        "unknown vehicle states were exposed as valid false values");
    require(
        (initial.header.snapshot_validity_low & static_cast<std::uint64_t>(snapshot_validity::profile_session)) != 0,
        "profile session validity missing at startup");
    require(initial.snapshot.prefix.profile_session_id != 0, "profile session id missing at startup");
    const auto initial_profile_session = initial.snapshot.prefix.profile_session_id;
    require((initial.header.sequence & 1ULL) == 0, "initial sequence is not stable");
    require(registered.events[SCS_TELEMETRY_EVENT_configuration] != nullptr, "configuration callback missing");
    require(registered.events[SCS_TELEMETRY_EVENT_gameplay] != nullptr, "gameplay callback missing");
    require(registered.channel_count >= 90, "complete snapshot channels were not registered");

    std::array truck_attributes{
        named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_id, "scania.s"),
        named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_brand, "Scania"),
        named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_name, "S"),
        named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_license_plate, "HC 034"),
        named_float(SCS_TELEMETRY_CONFIG_ATTRIBUTE_fuel_capacity, 600.0F),
        named_float(SCS_TELEMETRY_CONFIG_ATTRIBUTE_adblue_capacity, 80.0F),
        named_float(SCS_TELEMETRY_CONFIG_ATTRIBUTE_rpm_limit, 2'500.0F),
        scs_named_value_t{},
    };
    const scs_telemetry_configuration_t truck_configuration{
        SCS_TELEMETRY_CONFIG_truck,
        truck_attributes.data(),
    };
    registered.events[SCS_TELEMETRY_EVENT_configuration](
        SCS_TELEMETRY_EVENT_configuration,
        &truck_configuration,
        nullptr);
    registered.events[SCS_TELEMETRY_EVENT_configuration](
        SCS_TELEMETRY_EVENT_configuration,
        &truck_configuration,
        nullptr);

    std::array job_attributes{
        named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_cargo, "Medikamente"),
        named_float(SCS_TELEMETRY_CONFIG_ATTRIBUTE_cargo_mass, 18'500.0F),
        named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_source_city, "Berlin"),
        named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_source_company, "A"),
        named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_destination_city, "Paris"),
        named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_destination_company, "B"),
        named_s64(SCS_TELEMETRY_CONFIG_ATTRIBUTE_income, 42'000),
        named_u32(SCS_TELEMETRY_CONFIG_ATTRIBUTE_delivery_time, 15'000),
        named_u32(SCS_TELEMETRY_CONFIG_ATTRIBUTE_planned_distance_km, 1'200),
        scs_named_value_t{},
    };
    const scs_telemetry_configuration_t job_configuration{
        SCS_TELEMETRY_CONFIG_job,
        job_attributes.data(),
    };
    registered.events[SCS_TELEMETRY_EVENT_configuration](
        SCS_TELEMETRY_EVENT_configuration,
        &job_configuration,
        nullptr);
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto job_before_game_time = copy_frame(shared);
    require(
        (job_before_game_time.header.snapshot_validity_low
            & static_cast<std::uint64_t>(snapshot_validity::job_schedule)) == 0,
        "job schedule became valid before game time was available");
    require(
        (job_before_game_time.header.snapshot_validity_low
            & (1ULL << 31U)) == 0,
        "world placement became valid before the game delivered it");
    require(
        (job_before_game_time.header.snapshot_validity_low & (1ULL << 33U)) == 0,
        "protocol 1.1 published a reserved snapshot-validity bit");
    require(
        job_before_game_time.snapshot.prefix.profile_session_id == initial_profile_session,
        "truck configuration changed the profile session id");

    constexpr std::array trailer_config_ids{
        "trailer.0", "trailer.1", "trailer.2", "trailer.3", "trailer.4",
        "trailer.5", "trailer.6", "trailer.7", "trailer.8", "trailer.9",
    };
    for (std::uint32_t index = 0; index < trailer_capacity; ++index)
    {
        std::array trailer_attributes{
            named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_id, "krone.coolliner"),
            named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_brand, "Krone"),
            named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_name, "Cool Liner"),
            named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_license_plate, "TRAILER"),
            named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_license_plate_country, "DE"),
            named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_cargo_accessory_id, "cargo"),
            named_u32(SCS_TELEMETRY_CONFIG_ATTRIBUTE_wheel_count, 4),
            scs_named_value_t{},
        };
        const scs_telemetry_configuration_t trailer_configuration{
            trailer_config_ids[index],
            trailer_attributes.data(),
        };
        registered.events[SCS_TELEMETRY_EVENT_configuration](
            SCS_TELEMETRY_EVENT_configuration,
            &trailer_configuration,
            nullptr);
    }

    send_channel(SCS_TELEMETRY_CHANNEL_game_time, u32_value(12'345));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_engine_rpm, float_value(1'250.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_engine_gear, s32_value(8));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_displayed_gear, s32_value(7));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_cruise_control, float_value(25.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_input_steering, float_value(0.25F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_input_throttle, float_value(0.5F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_input_brake, float_value(0.1F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_input_clutch, float_value(0.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_local_linear_acceleration, fvector_value(0.0F, 0.0F, -1.5F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_fuel, float_value(300.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_fuel_average_consumption, float_value(30.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_fuel_range, float_value(1'000.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_adblue, float_value(40.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_navigation_distance, float_value(50'000.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_navigation_time, float_value(3'600.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_navigation_speed_limit, float_value(22.22F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_wear_engine, float_value(0.04F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_wear_transmission, float_value(0.05F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_wear_cabin, float_value(0.06F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_wear_chassis, float_value(0.07F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_wear_wheels, float_value(0.08F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_engine_enabled, bool_value(true));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_electric_enabled, bool_value(true));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_parking_brake, bool_value(false));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_motor_brake, bool_value(false));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_lblinker, bool_value(true));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_rblinker, bool_value(false));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_hazard_warning, bool_value(false));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_light_parking, bool_value(true));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_light_low_beam, bool_value(true));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_light_high_beam, bool_value(false));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_light_beacon, bool_value(false));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_light_brake, bool_value(false));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_light_reverse, bool_value(false));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_wipers, bool_value(true));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_differential_lock, bool_value(false));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_lift_axle, bool_value(false));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_retarder_level, u32_value(2));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_brake_air_pressure, float_value(120.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_oil_pressure, float_value(60.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_oil_temperature, float_value(90.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_water_temperature, float_value(85.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_battery_voltage, float_value(24.0F));
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_odometer, float_value(123.456F));
    send_channel(SCS_TELEMETRY_JOB_CHANNEL_cargo_damage, float_value(0.12F));
    send_channel(
        SCS_TELEMETRY_TRUCK_CHANNEL_world_placement,
        dplacement_value(-12'345.5, 87.25, 6'789.125, 0.25F, -0.03125F, 0.015625F));
    send_channel(SCS_TELEMETRY_CHANNEL_next_rest_stop, s32_value(437));
    for (scs_u32_t index = 0; index < 9; ++index)
        send_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_connected, index), bool_value(false));
    send_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_connected, 9), bool_value(true));
    send_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_connected, 9), bool_value(false));
    send_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_connected, 9), bool_value(true));
    send_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_cargo_damage, 9), float_value(0.03F));
    send_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_wear_body, 9), float_value(0.01F));
    send_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_wear_chassis, 9), float_value(0.02F));
    send_channel(indexed_trailer_channel(SCS_TELEMETRY_TRAILER_CHANNEL_wear_wheels, 9), float_value(0.04F));

    std::array delivered_attributes{
        named_s64(SCS_TELEMETRY_GAMEPLAY_EVENT_ATTRIBUTE_revenue, 40'000),
        named_s32(SCS_TELEMETRY_GAMEPLAY_EVENT_ATTRIBUTE_earned_xp, 1'500),
        named_float(SCS_TELEMETRY_GAMEPLAY_EVENT_ATTRIBUTE_cargo_damage, 0.12F),
        named_float(SCS_TELEMETRY_GAMEPLAY_EVENT_ATTRIBUTE_distance_km, 1'100.0F),
        scs_named_value_t{},
    };
    const scs_telemetry_gameplay_event_t delivered_event{
        SCS_TELEMETRY_GAMEPLAY_EVENT_job_delivered,
        delivered_attributes.data(),
    };
    registered.events[SCS_TELEMETRY_EVENT_gameplay](
        SCS_TELEMETRY_EVENT_gameplay,
        &delivered_event,
        nullptr);

    registered.events[SCS_TELEMETRY_EVENT_started](SCS_TELEMETRY_EVENT_started, nullptr, nullptr);
    scs_value_t speed{};
    speed.type = SCS_VALUE_TYPE_float;
    speed.value_float.value = 17.25F;
    const scs_telemetry_frame_start_t frame_start{0, 0, 1'000, 2'000, 1'500};
    registered.events[SCS_TELEMETRY_EVENT_frame_start](
        SCS_TELEMETRY_EVENT_frame_start,
        &frame_start,
        nullptr);
    registered.speed(SCS_TELEMETRY_TRUCK_CHANNEL_speed, SCS_U32_NIL, &speed, registered.speed_context);
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);

    const auto live = copy_frame(shared);
    require(live.header.sequence > initial.header.sequence && (live.header.sequence & 1ULL) == 0, "sequence did not advance atomically");
    require(live.header.monotonic_timestamp_ns > initial.header.monotonic_timestamp_ns, "freshness time did not advance");
    require(live.snapshot.driving.speed_metres_per_second == 17.25, "real SDK speed was not published");
    require(live.snapshot.prefix.simulation_time_ns == 2'000'000, "SDK simulation time was not published");
    require((live.header.snapshot_validity_low & static_cast<std::uint64_t>(snapshot_validity::speed)) != 0, "speed validity missing");
    require((live.header.writer_state_flags & static_cast<std::uint64_t>(writer_state::live)) != 0, "live writer state missing");
    require((live.snapshot.prefix.state_low & static_cast<std::uint64_t>(snapshot_state::game_paused)) == 0, "pause state remained set");
    require(
        (live.header.snapshot_validity_low & static_cast<std::uint64_t>(snapshot_validity::state_flags)) != 0,
        "complete vehicle states did not become valid");
    require(live.snapshot.prefix.game_time_minutes == 12'345, "game time missing");
    require(live.snapshot.driving.engine_rpm == 1'250.0, "engine RPM missing");
    require(live.snapshot.driving.selected_gear == 8 && live.snapshot.driving.displayed_gear == 7, "gear fields missing");
    require(live.snapshot.fuel.amount_litres == 300.0 && live.snapshot.fuel.capacity_litres == 600.0, "fuel fields missing");
    require(live.snapshot.fuel.estimated_range_metres == 1'000'000.0, "fuel range conversion missing");
    require(live.snapshot.navigation.remaining_distance_metres == 50'000.0, "navigation fields missing");
    require(live.snapshot.job.income == 42'000 && live.snapshot.job.cargo_damage_ratio > 0.11, "job fields missing");
    require(
        (live.header.snapshot_validity_low & static_cast<std::uint64_t>(snapshot_validity::job_schedule)) != 0,
        "job schedule did not become valid with game time");
    require(live.snapshot.job.reserved_start_game_time_minutes == 0, "job start time was invented from observation time");
    require(read_utf8(live.snapshot.cargo_name) == "Medikamente", "cargo name missing");
    require(live.snapshot.wear.engine_ratio > 0.03, "wear fields missing");
    require(live.snapshot.vehicle_indicators.retarder_level == 2, "indicator fields missing");
    require(
        std::abs(live.snapshot.vehicle_indicators.brake_air_pressure_pascals - 827'370.875) < 1.0,
        "brake air pressure was not converted from PSI to pascals");
    require(
        std::abs(live.snapshot.vehicle_indicators.oil_pressure_pascals - 413'685.4375) < 1.0,
        "oil pressure was not converted from PSI to pascals");
    require(live.snapshot.odometer.truck_odometer_metres > 123'455.0, "odometer conversion missing");
    require(read_utf8(live.snapshot.truck_make) == "Scania", "truck identity missing");
    require(live.snapshot.prefix.trailer_count == 10, "all ten trailers were not published");
    require((live.snapshot.trailers[9].state & static_cast<std::uint64_t>(trailer_state::attached)) != 0, "trailer attachment missing");
    require(live.snapshot.trailers[9].cargo_damage_ratio > 0.02, "trailer cargo damage missing");
    require(
        (live.snapshot.trailers[9].validity & (1ULL << 12U)) == 0,
        "protocol 1.0 published a reserved trailer-validity bit");
    require(live.snapshot.trailers[9].reserved_wheel_count == 0, "reserved trailer field was not zero");
    constexpr auto world_bits = static_cast<std::uint64_t>(snapshot_validity::world_placement)
        | static_cast<std::uint64_t>(snapshot_validity::rest_stop);
    require((live.header.snapshot_validity_low & world_bits) == world_bits, "world placement or rest stop validity missing");
    require(
        live.snapshot.world.position_x_metres == -12'345.5 && live.snapshot.world.position_y_metres == 87.25
            && live.snapshot.world.position_z_metres == 6'789.125,
        "world position was not published");
    require(
        live.snapshot.world.heading_turns == 0.25F && live.snapshot.world.pitch_turns == -0.03125F
            && live.snapshot.world.roll_turns == 0.015625F,
        "world orientation was not published");
    require(live.snapshot.world.rest_stop_minutes == 437, "time until rest was not published");
    for (const auto byte : live.snapshot.world.reserved)
        require(byte == 0, "reserved world bytes were not zero");
    for (const auto byte : live.snapshot.reserved_tail)
        require(byte == 0, "reserved snapshot tail was not zero");

    send_channel(
        SCS_TELEMETRY_TRUCK_CHANNEL_world_placement,
        dplacement_value(std::numeric_limits<double>::quiet_NaN(), 87.25, 6'789.125, 0.25F, 0.0F, 0.0F));
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto broken_position = copy_frame(shared);
    require(
        (broken_position.header.snapshot_validity_low
            & static_cast<std::uint64_t>(snapshot_validity::world_placement)) == 0,
        "a non-finite position stayed valid");
    require(
        (broken_position.header.snapshot_validity_low
            & static_cast<std::uint64_t>(snapshot_validity::rest_stop)) != 0,
        "a broken position invalidated the unrelated rest stop time");
    require(
        broken_position.snapshot.world.position_x_metres == -12'345.5,
        "a rejected position overwrote the last good one");

    send_channel(
        SCS_TELEMETRY_TRUCK_CHANNEL_world_placement,
        dplacement_value(1.0, 2.0, 3.0, std::numeric_limits<float>::infinity(), 0.0F, 0.0F));
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    require(
        (copy_frame(shared).header.snapshot_validity_low
            & static_cast<std::uint64_t>(snapshot_validity::world_placement)) == 0,
        "a non-finite heading stayed valid");

    send_channel(
        SCS_TELEMETRY_TRUCK_CHANNEL_world_placement,
        dplacement_value(10.5, 20.25, -30.125, 0.75F, 0.0F, 0.0F));
    const auto& rest_channel = find_channel(SCS_TELEMETRY_CHANNEL_next_rest_stop);
    rest_channel.callback(rest_channel.name.data(), SCS_U32_NIL, nullptr, rest_channel.context);
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto recovered_position = copy_frame(shared);
    require(
        (recovered_position.header.snapshot_validity_low
            & static_cast<std::uint64_t>(snapshot_validity::world_placement)) != 0
            && recovered_position.snapshot.world.position_z_metres == -30.125
            && recovered_position.snapshot.world.heading_turns == 0.75F,
        "a valid position after a broken one was not published");
    require(
        (recovered_position.header.snapshot_validity_low
            & static_cast<std::uint64_t>(snapshot_validity::rest_stop)) == 0,
        "an unavailable rest stop time stayed valid");

    require(live.header.newest_event_id == 1 && live.header.oldest_event_id == 1, "gameplay event ring not advanced");
    require(live.events[0].type == static_cast<std::uint16_t>(event_type::job_delivered), "delivered event not preserved");
    require(live.events[0].integer_0 == 40'000 && live.events[0].integer_1 == 1'500, "delivered event payload missing");

    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_input_throttle, float_value(1.5F));
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto invalid_inputs = copy_frame(shared);
    require(
        (invalid_inputs.header.snapshot_validity_low
            & static_cast<std::uint64_t>(snapshot_validity::driving_inputs)) == 0,
        "out-of-range pedal input remained valid");
    send_channel(SCS_TELEMETRY_TRUCK_CHANNEL_input_throttle, float_value(0.5F));

    std::array cancelled_attributes{
        named_s64(SCS_TELEMETRY_GAMEPLAY_EVENT_ATTRIBUTE_cancel_penalty, -2'500),
        scs_named_value_t{},
    };
    const scs_telemetry_gameplay_event_t cancelled_event{
        SCS_TELEMETRY_GAMEPLAY_EVENT_job_cancelled,
        cancelled_attributes.data(),
    };
    registered.events[SCS_TELEMETRY_EVENT_gameplay](
        SCS_TELEMETRY_EVENT_gameplay,
        &cancelled_event,
        nullptr);
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto cancelled = copy_frame(shared);
    require(cancelled.header.newest_event_id == 2, "cancelled event did not advance the ring");
    require(cancelled.events[1].type == static_cast<std::uint16_t>(event_type::job_cancelled), "cancelled event not preserved");
    require(cancelled.events[1].integer_0 == -2'500, "cancelled event payload missing");
    for (std::uint32_t event = 0; event < event_capacity; ++event)
    {
        registered.events[SCS_TELEMETRY_EVENT_gameplay](
            SCS_TELEMETRY_EVENT_gameplay,
            &cancelled_event,
            nullptr);
    }
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto overflowed = copy_frame(shared);
    require(overflowed.header.newest_event_id == 66, "event burst was not preserved");
    require(overflowed.header.oldest_event_id == 3, "event ring did not retain the exact capacity");
    require(overflowed.header.event_overflow_count == 2, "event overflow counter is wrong");

    std::array removed_trailer_attributes{scs_named_value_t{}};
    const scs_telemetry_configuration_t removed_trailer_configuration{
        "trailer.9",
        removed_trailer_attributes.data(),
    };
    registered.events[SCS_TELEMETRY_EVENT_configuration](
        SCS_TELEMETRY_EVENT_configuration,
        &removed_trailer_configuration,
        nullptr);
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto removed_trailer = copy_frame(shared);
    require(removed_trailer.snapshot.prefix.trailer_count == 9, "removed trailer remained present");
    require(
        (removed_trailer.snapshot.prefix.state_low
            & static_cast<std::uint64_t>(snapshot_state::trailer_attached)) == 0,
        "removed trailer kept the global attachment state active");
    require(removed_trailer.header.newest_event_id == 66, "trailer removal invented a gameplay event");

    const char invalid_utf8[]{static_cast<char>(0xC3), '(', '\0'};
    std::array invalid_job_attributes{
        named_string(SCS_TELEMETRY_CONFIG_ATTRIBUTE_cargo, invalid_utf8),
        named_float(SCS_TELEMETRY_CONFIG_ATTRIBUTE_cargo_mass, 1'000.0F),
        scs_named_value_t{},
    };
    const scs_telemetry_configuration_t invalid_job_configuration{
        SCS_TELEMETRY_CONFIG_job,
        invalid_job_attributes.data(),
    };
    registered.events[SCS_TELEMETRY_EVENT_configuration](
        SCS_TELEMETRY_EVENT_configuration,
        &invalid_job_configuration,
        nullptr);
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto invalid_text = copy_frame(shared);
    require(
        (invalid_text.snapshot.cargo_name.flags & static_cast<std::uint16_t>(utf8_flags::valid)) == 0,
        "invalid UTF-8 source was published as valid");

    std::array no_job_attributes{scs_named_value_t{}};
    const scs_telemetry_configuration_t no_job_configuration{
        SCS_TELEMETRY_CONFIG_job,
        no_job_attributes.data(),
    };
    registered.events[SCS_TELEMETRY_EVENT_configuration](
        SCS_TELEMETRY_EVENT_configuration,
        &no_job_configuration,
        nullptr);
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto no_job = copy_frame(shared);
    require(
        (no_job.header.snapshot_validity_low & static_cast<std::uint64_t>(snapshot_validity::job_identity)) != 0,
        "explicit empty job configuration was confused with unknown job data");
    require(
        (no_job.snapshot.prefix.state_low & static_cast<std::uint64_t>(snapshot_state::job_active)) == 0,
        "empty job configuration kept an active job");
    require(
        (no_job.header.snapshot_validity_low & (static_cast<std::uint64_t>(snapshot_validity::job_schedule)
            | static_cast<std::uint64_t>(snapshot_validity::job_economics)
            | static_cast<std::uint64_t>(snapshot_validity::cargo))) == 0,
        "empty job configuration retained stale job details");
    require(no_job.header.newest_event_id == 66, "empty job configuration invented a gameplay event");

    registered.speed(SCS_TELEMETRY_TRUCK_CHANNEL_speed, SCS_U32_NIL, nullptr, registered.speed_context);
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto unavailable = copy_frame(shared);
    require(
        (unavailable.header.snapshot_validity_low & static_cast<std::uint64_t>(snapshot_validity::speed)) == 0,
        "unavailable speed remained valid");

    registered.events[SCS_TELEMETRY_EVENT_paused](SCS_TELEMETRY_EVENT_paused, nullptr, nullptr);
    const auto paused = copy_frame(shared);
    require(paused.header.sequence > live.header.sequence && (paused.header.sequence & 1ULL) == 0, "pause publication did not advance sequence");
    require(paused.header.monotonic_timestamp_ns >= live.header.monotonic_timestamp_ns, "pause freshness time moved backwards");
    require((paused.header.writer_state_flags & static_cast<std::uint64_t>(writer_state::paused)) != 0, "pause writer state missing");
    require((paused.snapshot.prefix.state_low & static_cast<std::uint64_t>(snapshot_state::game_paused)) != 0, "pause snapshot state missing");
    require(registered.log_calls == 0, "telemetry callbacks performed logging");

    const auto previous_writer_session = paused.header.writer_session_id;
    plugin.shutdown();
    require(
        plugin.initialize(SCS_TELEMETRY_VERSION_CURRENT, &params) == SCS_RESULT_ok,
        "plugin could not reconnect while a reader kept the mapping alive");
    const auto reconnected = copy_frame(shared);
    require(
        (reconnected.header.snapshot_validity_low & static_cast<std::uint64_t>(snapshot_validity::job_identity)) == 0,
        "new writer session invented knowledge of an absent job");
    require(reconnected.header.writer_session_id != previous_writer_session, "reconnect reused writer session id");
    require((reconnected.header.sequence & 1ULL) == 0, "reconnected frame is unstable");
    require(
        (reconnected.header.snapshot_validity_low & world_bits) == 0
            && reconnected.snapshot.world.position_x_metres == 0.0,
        "new writer session kept the previous world placement");

    // A game build without the two additional channels must keep all 1.0 data.
    plugin.shutdown();
    registered.reject_world_channels = true;
    require(
        plugin.initialize(SCS_TELEMETRY_VERSION_CURRENT, &params) == SCS_RESULT_ok,
        "plugin refused a game that does not offer the optional world channels");
    registered.reject_world_channels = false;
    registered.speed(SCS_TELEMETRY_TRUCK_CHANNEL_speed, SCS_U32_NIL, &speed, registered.speed_context);
    registered.events[SCS_TELEMETRY_EVENT_frame_end](SCS_TELEMETRY_EVENT_frame_end, nullptr, nullptr);
    const auto without_world = copy_frame(shared);
    require(
        (without_world.header.snapshot_validity_low & world_bits) == 0,
        "world data became valid although its channels were rejected");
    require(
        (without_world.header.snapshot_validity_low & static_cast<std::uint64_t>(snapshot_validity::speed)) != 0
            && without_world.snapshot.driving.speed_metres_per_second == 17.25,
        "rejected optional channels broke the required telemetry");
    plugin.shutdown();
    UnmapViewOfFile(view);
    CloseHandle(mapping);

    params.common.game_id = "ats";
    require(
        plugin.initialize(SCS_TELEMETRY_VERSION_CURRENT, &params) == SCS_RESULT_unsupported,
        "plugin accepted a non-ETS2 game id");
    params.common.game_id = SCS_GAME_ID_EUT2;

    const auto too_small_mapping = CreateFileMappingW(
        INVALID_HANDLE_VALUE,
        nullptr,
        PAGE_READWRITE,
        0,
        4'096,
        test_mapping_name);
    require(too_small_mapping != nullptr, "could not create undersized mapping fixture");
    require(
        plugin.initialize(SCS_TELEMETRY_VERSION_CURRENT, &params) == SCS_RESULT_generic_error,
        "plugin accepted an undersized surviving mapping");
    CloseHandle(too_small_mapping);
}
} // namespace

int main()
{
    try
    {
        run_plugin_behavior();
        return 0;
    }
    catch (const std::exception& error)
    {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
