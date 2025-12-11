#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <initializer_list>
#include <limits>
#include <string_view>

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <Windows.h>
#include <bcrypt.h>

#include <common/scssdk_telemetry_common_channels.h>
#include <common/scssdk_telemetry_common_configs.h>
#include <common/scssdk_telemetry_common_gameplay_events.h>
#include <common/scssdk_telemetry_job_common_channels.h>
#include <common/scssdk_telemetry_trailer_common_channels.h>
#include <common/scssdk_telemetry_truck_common_channels.h>
#include <eurotrucks2/scssdk_eut2.h>
#include <haulcue/telemetry_v1.hpp>
#include <scssdk_telemetry.h>

namespace
{
using namespace haulcue::protocol::v1;

constexpr double pascals_per_psi = 6'894.757293168;

struct plugin_runtime final
{
    HANDLE mapping{};
    telemetry_frame* frame{};
    LARGE_INTEGER clock_start{};
    LARGE_INTEGER clock_frequency{};
    telemetry_snapshot snapshot{};
    std::array<event_record, event_capacity> pending_events{};
    std::uint64_t available_channels{};
    std::uint64_t configuration_validity{};
    std::uint32_t pending_event_count{};
    std::uint32_t dropped_pending_events{};
    std::uint64_t simulation_time_ns{};
    bool cargo_configuration_valid{};
    bool job_schedule_configuration_valid{};
    bool engine_rpm_limit_valid{};
    bool adblue_capacity_valid{};
    bool paused{true};
};

plugin_runtime runtime{};

#ifdef HAULCUE_TEST_MAPPING_SUFFIX
constexpr wchar_t active_mapping_name[] =
    L"Local\\HaulCue.Tests.PluginBehavior." HAULCUE_TEST_MAPPING_SUFFIX;
#else
constexpr auto active_mapping_name = mapping_name;
#endif

[[nodiscard]] constexpr std::uint64_t bits(const writer_state value) noexcept
{
    return static_cast<std::uint64_t>(value);
}

[[nodiscard]] constexpr std::uint64_t bits(const snapshot_validity value) noexcept
{
    return static_cast<std::uint64_t>(value);
}

[[nodiscard]] constexpr std::uint64_t bits(const snapshot_state value) noexcept
{
    return static_cast<std::uint64_t>(value);
}

[[nodiscard]] constexpr std::uint64_t bits(const trailer_validity value) noexcept
{
    return static_cast<std::uint64_t>(value);
}

[[nodiscard]] constexpr std::uint64_t bits(const trailer_state value) noexcept
{
    return static_cast<std::uint64_t>(value);
}

[[nodiscard]] constexpr std::uint64_t bits(const event_validity value) noexcept
{
    return static_cast<std::uint64_t>(value);
}

enum class channel_id : std::uint8_t
{
    game_time,
    speed,
    engine_rpm,
    selected_gear,
    displayed_gear,
    cruise_control,
    steering,
    throttle,
    brake,
    clutch,
    acceleration,
    fuel_amount,
    fuel_consumption,
    fuel_range,
    adblue_amount,
    navigation_distance,
    navigation_time,
    navigation_speed_limit,
    wear_engine,
    wear_transmission,
    wear_cabin,
    wear_chassis,
    wear_wheels,
    parking_brake,
    motor_brake,
    electric_enabled,
    engine_enabled,
    left_blinker,
    right_blinker,
    hazard_warning,
    light_parking,
    light_low_beam,
    light_high_beam,
    light_beacon,
    light_brake,
    light_reverse,
    wipers,
    differential_lock,
    lift_axle,
    retarder_level,
    brake_air_pressure,
    oil_pressure,
    oil_temperature,
    water_temperature,
    battery_voltage,
    odometer,
    job_cargo_damage,
    world_placement,
    rest_stop,
};

struct channel_registration final
{
    const char* name;
    scs_value_type_t type;
    channel_id id;
};

constexpr std::array channel_registrations{
    channel_registration{SCS_TELEMETRY_CHANNEL_game_time, SCS_VALUE_TYPE_u32, channel_id::game_time},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_speed, SCS_VALUE_TYPE_float, channel_id::speed},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_engine_rpm, SCS_VALUE_TYPE_float, channel_id::engine_rpm},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_engine_gear, SCS_VALUE_TYPE_s32, channel_id::selected_gear},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_displayed_gear, SCS_VALUE_TYPE_s32, channel_id::displayed_gear},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_cruise_control, SCS_VALUE_TYPE_float, channel_id::cruise_control},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_input_steering, SCS_VALUE_TYPE_float, channel_id::steering},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_input_throttle, SCS_VALUE_TYPE_float, channel_id::throttle},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_input_brake, SCS_VALUE_TYPE_float, channel_id::brake},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_input_clutch, SCS_VALUE_TYPE_float, channel_id::clutch},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_local_linear_acceleration, SCS_VALUE_TYPE_fvector, channel_id::acceleration},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_fuel, SCS_VALUE_TYPE_float, channel_id::fuel_amount},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_fuel_average_consumption, SCS_VALUE_TYPE_float, channel_id::fuel_consumption},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_fuel_range, SCS_VALUE_TYPE_float, channel_id::fuel_range},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_adblue, SCS_VALUE_TYPE_float, channel_id::adblue_amount},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_navigation_distance, SCS_VALUE_TYPE_float, channel_id::navigation_distance},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_navigation_time, SCS_VALUE_TYPE_float, channel_id::navigation_time},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_navigation_speed_limit, SCS_VALUE_TYPE_float, channel_id::navigation_speed_limit},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_wear_engine, SCS_VALUE_TYPE_float, channel_id::wear_engine},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_wear_transmission, SCS_VALUE_TYPE_float, channel_id::wear_transmission},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_wear_cabin, SCS_VALUE_TYPE_float, channel_id::wear_cabin},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_wear_chassis, SCS_VALUE_TYPE_float, channel_id::wear_chassis},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_wear_wheels, SCS_VALUE_TYPE_float, channel_id::wear_wheels},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_parking_brake, SCS_VALUE_TYPE_bool, channel_id::parking_brake},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_motor_brake, SCS_VALUE_TYPE_bool, channel_id::motor_brake},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_electric_enabled, SCS_VALUE_TYPE_bool, channel_id::electric_enabled},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_engine_enabled, SCS_VALUE_TYPE_bool, channel_id::engine_enabled},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_lblinker, SCS_VALUE_TYPE_bool, channel_id::left_blinker},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_rblinker, SCS_VALUE_TYPE_bool, channel_id::right_blinker},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_hazard_warning, SCS_VALUE_TYPE_bool, channel_id::hazard_warning},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_light_parking, SCS_VALUE_TYPE_bool, channel_id::light_parking},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_light_low_beam, SCS_VALUE_TYPE_bool, channel_id::light_low_beam},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_light_high_beam, SCS_VALUE_TYPE_bool, channel_id::light_high_beam},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_light_beacon, SCS_VALUE_TYPE_bool, channel_id::light_beacon},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_light_brake, SCS_VALUE_TYPE_bool, channel_id::light_brake},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_light_reverse, SCS_VALUE_TYPE_bool, channel_id::light_reverse},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_wipers, SCS_VALUE_TYPE_bool, channel_id::wipers},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_differential_lock, SCS_VALUE_TYPE_bool, channel_id::differential_lock},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_lift_axle, SCS_VALUE_TYPE_bool, channel_id::lift_axle},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_retarder_level, SCS_VALUE_TYPE_u32, channel_id::retarder_level},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_brake_air_pressure, SCS_VALUE_TYPE_float, channel_id::brake_air_pressure},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_oil_pressure, SCS_VALUE_TYPE_float, channel_id::oil_pressure},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_oil_temperature, SCS_VALUE_TYPE_float, channel_id::oil_temperature},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_water_temperature, SCS_VALUE_TYPE_float, channel_id::water_temperature},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_battery_voltage, SCS_VALUE_TYPE_float, channel_id::battery_voltage},
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_odometer, SCS_VALUE_TYPE_float, channel_id::odometer},
    channel_registration{SCS_TELEMETRY_JOB_CHANNEL_cargo_damage, SCS_VALUE_TYPE_float, channel_id::job_cargo_damage},
};

// Protocol 1.1 additions. They only feed their own validity bits, so a game
// build that does not offer one of them keeps the complete 1.0 telemetry.
constexpr std::array optional_channel_registrations{
    channel_registration{SCS_TELEMETRY_TRUCK_CHANNEL_world_placement, SCS_VALUE_TYPE_dplacement, channel_id::world_placement},
    channel_registration{SCS_TELEMETRY_CHANNEL_next_rest_stop, SCS_VALUE_TYPE_s32, channel_id::rest_stop},
};

static_assert(static_cast<unsigned>(channel_id::rest_stop) < 64U, "channel availability is a 64-bit mask");

enum class trailer_channel_id : std::uint8_t
{
    connected,
    cargo_damage,
    wear_body,
    wear_chassis,
    wear_wheels,
};

struct trailer_channel_context final
{
    trailer_channel_id id;
    std::uint32_t index;
};

struct trailer_channel_registration final
{
    const char* base_name;
    scs_value_type_t type;
    trailer_channel_id id;
};

constexpr std::array trailer_channel_registrations{
    trailer_channel_registration{SCS_TELEMETRY_TRAILER_CHANNEL_connected, SCS_VALUE_TYPE_bool, trailer_channel_id::connected},
    trailer_channel_registration{SCS_TELEMETRY_TRAILER_CHANNEL_cargo_damage, SCS_VALUE_TYPE_float, trailer_channel_id::cargo_damage},
    trailer_channel_registration{SCS_TELEMETRY_TRAILER_CHANNEL_wear_body, SCS_VALUE_TYPE_float, trailer_channel_id::wear_body},
    trailer_channel_registration{SCS_TELEMETRY_TRAILER_CHANNEL_wear_chassis, SCS_VALUE_TYPE_float, trailer_channel_id::wear_chassis},
    trailer_channel_registration{SCS_TELEMETRY_TRAILER_CHANNEL_wear_wheels, SCS_VALUE_TYPE_float, trailer_channel_id::wear_wheels},
};

constexpr std::size_t trailer_channel_name_capacity = 48;
std::array<trailer_channel_context, trailer_capacity * trailer_channel_registrations.size()>
    trailer_channel_contexts{};
std::array<std::array<char, trailer_channel_name_capacity>,
    trailer_capacity * trailer_channel_registrations.size()> trailer_channel_names{};
trailer_channel_context legacy_connected_context{trailer_channel_id::connected, 0};

[[nodiscard]] bool write_indexed_trailer_channel_name(
    std::array<char, trailer_channel_name_capacity>& destination,
    const char* const base_name,
    const std::uint32_t index) noexcept
{
    constexpr std::string_view prefix{"trailer."};
    const std::string_view source{base_name == nullptr ? "" : base_name};
    if (!source.starts_with(prefix) || index >= trailer_capacity) return false;

    const auto suffix = source.substr(prefix.size());
    const auto required = prefix.size() + 2 + suffix.size();
    if (required >= destination.size()) return false;

    std::fill(destination.begin(), destination.end(), '\0');
    std::copy(prefix.begin(), prefix.end(), destination.begin());
    destination[prefix.size()] = static_cast<char>('0' + index);
    destination[prefix.size() + 1] = '.';
    std::copy(suffix.begin(), suffix.end(), destination.begin() + prefix.size() + 2);
    return true;
}

void close_mapping() noexcept
{
    if (runtime.frame != nullptr)
    {
        UnmapViewOfFile(runtime.frame);
        runtime.frame = nullptr;
    }
    if (runtime.mapping != nullptr)
    {
        CloseHandle(runtime.mapping);
        runtime.mapping = nullptr;
    }
}

[[nodiscard]] std::uint64_t monotonic_nanoseconds() noexcept
{
    LARGE_INTEGER now{};
    if (runtime.clock_frequency.QuadPart <= 0 || !QueryPerformanceCounter(&now)) return 0;

    const auto elapsed = static_cast<std::uint64_t>(now.QuadPart - runtime.clock_start.QuadPart);
    const auto frequency = static_cast<std::uint64_t>(runtime.clock_frequency.QuadPart);
    const auto seconds = elapsed / frequency;
    const auto remainder = elapsed % frequency;
    constexpr auto nanoseconds_per_second = 1'000'000'000ULL;
    if (seconds > std::numeric_limits<std::uint64_t>::max() / nanoseconds_per_second)
        return std::numeric_limits<std::uint64_t>::max();
    return seconds * nanoseconds_per_second + remainder * nanoseconds_per_second / frequency;
}

[[nodiscard]] bool create_mapping() noexcept
{
    runtime.mapping = CreateFileMappingW(
        INVALID_HANDLE_VALUE,
        nullptr,
        PAGE_READWRITE,
        0,
        frame_size,
        active_mapping_name);
    if (runtime.mapping == nullptr) return false;

    runtime.frame = static_cast<telemetry_frame*>(
        MapViewOfFile(runtime.mapping, FILE_MAP_ALL_ACCESS, 0, 0, frame_size));
    if (runtime.frame == nullptr)
    {
        close_mapping();
        return false;
    }
    return true;
}

[[nodiscard]] std::uint64_t create_writer_session_id() noexcept
{
    std::uint64_t value{};
    if (BCryptGenRandom(
            nullptr,
            reinterpret_cast<PUCHAR>(&value),
            static_cast<ULONG>(sizeof(value)),
            BCRYPT_USE_SYSTEM_PREFERRED_RNG) < 0)
        return 0;
    return value == 0 ? 1 : value;
}

void begin_write() noexcept
{
    const auto sequence = reinterpret_cast<volatile LONG64*>(&runtime.frame->header.sequence);
    static_cast<void>(InterlockedIncrement64(sequence));
    MemoryBarrier();
}

void end_write() noexcept
{
    MemoryBarrier();
    const auto sequence = reinterpret_cast<volatile LONG64*>(&runtime.frame->header.sequence);
    static_cast<void>(InterlockedIncrement64(sequence));
}

void begin_initialization() noexcept
{
    const auto sequence = reinterpret_cast<volatile LONG64*>(&runtime.frame->header.sequence);
    static_cast<void>(InterlockedExchange64(sequence, 1));
    MemoryBarrier();
}

void end_initialization() noexcept
{
    MemoryBarrier();
    const auto sequence = reinterpret_cast<volatile LONG64*>(&runtime.frame->header.sequence);
    static_cast<void>(InterlockedExchange64(sequence, 2));
}

[[nodiscard]] constexpr std::uint64_t channel_bit(const channel_id id) noexcept
{
    return 1ULL << static_cast<unsigned>(id);
}

void set_available(const channel_id id, const bool available) noexcept
{
    if (available) runtime.available_channels |= channel_bit(id);
    else runtime.available_channels &= ~channel_bit(id);
}

[[nodiscard]] bool is_available(const channel_id id) noexcept
{
    return (runtime.available_channels & channel_bit(id)) != 0;
}

[[nodiscard]] bool all_available(std::initializer_list<channel_id> ids) noexcept
{
    for (const auto id : ids)
    {
        if (!is_available(id)) return false;
    }
    return true;
}

[[nodiscard]] bool trailer_attachment_states_known() noexcept
{
    if ((runtime.configuration_validity & bits(snapshot_validity::trailer_list)) == 0)
        return false;
    for (std::uint32_t index = 0; index < runtime.snapshot.prefix.trailer_count; ++index)
    {
        const auto& trailer = runtime.snapshot.trailers[index];
        if ((trailer.validity & bits(trailer_validity::present)) != 0
            && (trailer.validity & bits(trailer_validity::attachment_state)) == 0)
            return false;
    }
    return true;
}

[[nodiscard]] bool is_utf8_continuation(const unsigned char value) noexcept
{
    return value >= 0x80U && value <= 0xBFU;
}

[[nodiscard]] bool valid_utf8_sequence(const char* const value, std::size_t& length) noexcept
{
    const auto first = static_cast<unsigned char>(value[0]);
    if (first <= 0x7FU)
    {
        length = 1;
        return true;
    }
    if (first >= 0xC2U && first <= 0xDFU)
    {
        if (value[1] == '\0' || !is_utf8_continuation(static_cast<unsigned char>(value[1]))) return false;
        length = 2;
        return true;
    }
    if (first >= 0xE0U && first <= 0xEFU)
    {
        if (value[1] == '\0') return false;
        const auto second = static_cast<unsigned char>(value[1]);
        const auto second_valid = first == 0xE0U
            ? second >= 0xA0U && second <= 0xBFU
            : first == 0xEDU
                ? second >= 0x80U && second <= 0x9FU
                : is_utf8_continuation(second);
        if (!second_valid || value[2] == '\0'
            || !is_utf8_continuation(static_cast<unsigned char>(value[2]))) return false;
        length = 3;
        return true;
    }
    if (first >= 0xF0U && first <= 0xF4U)
    {
        if (value[1] == '\0') return false;
        const auto second = static_cast<unsigned char>(value[1]);
        const auto second_valid = first == 0xF0U
            ? second >= 0x90U && second <= 0xBFU
            : first == 0xF4U
                ? second >= 0x80U && second <= 0x8FU
                : is_utf8_continuation(second);
        if (!second_valid || value[2] == '\0'
            || !is_utf8_continuation(static_cast<unsigned char>(value[2]))
            || value[3] == '\0'
            || !is_utf8_continuation(static_cast<unsigned char>(value[3]))) return false;
        length = 4;
        return true;
    }
    return false;
}

template <typename Utf8Field>
void write_utf8(Utf8Field& destination, const char* const value) noexcept
{
    destination = {};
    if (value == nullptr) return;
    std::size_t source_offset{};
    std::size_t bytes{};
    bool truncated{};
    while (value[source_offset] != '\0')
    {
        std::size_t sequence_bytes{};
        if (!valid_utf8_sequence(value + source_offset, sequence_bytes))
        {
            destination = {};
            return;
        }
        if (bytes + sequence_bytes <= destination.bytes.size() && !truncated)
        {
            std::memcpy(destination.bytes.data() + bytes, value + source_offset, sequence_bytes);
            bytes += sequence_bytes;
        }
        else
        {
            truncated = true;
        }
        source_offset += sequence_bytes;
    }
    destination.byte_length = static_cast<std::uint16_t>(bytes);
    destination.flags = static_cast<std::uint16_t>(utf8_flags::valid)
        | (truncated ? static_cast<std::uint16_t>(utf8_flags::truncated) : 0U);
}

void set_state(const snapshot_state state, const bool enabled) noexcept
{
    if (enabled) runtime.snapshot.prefix.state_low |= bits(state);
    else runtime.snapshot.prefix.state_low &= ~bits(state);
}

[[nodiscard]] std::uint64_t compute_snapshot_validity() noexcept
{
    auto result = bits(snapshot_validity::game_identity) | runtime.configuration_validity;
    const auto add = [&result](const bool condition, const snapshot_validity value) noexcept {
        if (condition) result |= bits(value);
    };
    add(is_available(channel_id::game_time), snapshot_validity::game_time);
    add(is_available(channel_id::speed), snapshot_validity::speed);
    add(is_available(channel_id::engine_rpm) && runtime.engine_rpm_limit_valid, snapshot_validity::engine_rpm);
    add(all_available({channel_id::selected_gear, channel_id::displayed_gear}), snapshot_validity::gear);
    add(is_available(channel_id::cruise_control), snapshot_validity::cruise_control);
    add(all_available({channel_id::steering, channel_id::throttle, channel_id::brake, channel_id::clutch}), snapshot_validity::driving_inputs);
    add(is_available(channel_id::acceleration), snapshot_validity::acceleration);
    add(is_available(channel_id::fuel_amount), snapshot_validity::fuel_amount);
    add(is_available(channel_id::fuel_consumption), snapshot_validity::fuel_consumption);
    add(is_available(channel_id::fuel_range), snapshot_validity::fuel_range);
    add(is_available(channel_id::adblue_amount) && runtime.adblue_capacity_valid, snapshot_validity::adblue);
    add(is_available(channel_id::navigation_distance), snapshot_validity::navigation_distance);
    add(is_available(channel_id::navigation_time), snapshot_validity::navigation_time);
    add(is_available(channel_id::navigation_speed_limit), snapshot_validity::navigation_speed_limit);
    add(all_available({
            channel_id::cruise_control,
            channel_id::parking_brake,
            channel_id::motor_brake,
            channel_id::electric_enabled,
            channel_id::engine_enabled,
            channel_id::left_blinker,
            channel_id::right_blinker,
            channel_id::hazard_warning,
            channel_id::light_parking,
            channel_id::light_low_beam,
            channel_id::light_high_beam,
            channel_id::light_beacon,
            channel_id::light_brake,
            channel_id::light_reverse,
            channel_id::wipers,
            channel_id::differential_lock,
            channel_id::lift_axle,
            channel_id::retarder_level})
            && trailer_attachment_states_known(),
        snapshot_validity::state_flags);
    add(runtime.cargo_configuration_valid && is_available(channel_id::job_cargo_damage), snapshot_validity::cargo);
    add(is_available(channel_id::wear_engine), snapshot_validity::wear_engine);
    add(is_available(channel_id::wear_transmission), snapshot_validity::wear_transmission);
    add(is_available(channel_id::wear_cabin), snapshot_validity::wear_cabin);
    add(is_available(channel_id::wear_chassis), snapshot_validity::wear_chassis);
    add(is_available(channel_id::wear_wheels), snapshot_validity::wear_wheels);
    add(all_available({
        channel_id::wipers,
        channel_id::retarder_level,
        channel_id::brake_air_pressure,
        channel_id::oil_pressure,
        channel_id::oil_temperature,
        channel_id::water_temperature,
        channel_id::battery_voltage}), snapshot_validity::vehicle_indicators);
    add(is_available(channel_id::odometer), snapshot_validity::truck_odometer);
    add(is_available(channel_id::world_placement), snapshot_validity::world_placement);
    add(is_available(channel_id::rest_stop), snapshot_validity::rest_stop);
    return result;
}

void publish_pending_events(mapping_header& header) noexcept
{
    header.dropped_callback_count += runtime.dropped_pending_events;
    runtime.dropped_pending_events = 0;
    for (std::uint32_t index = 0; index < runtime.pending_event_count; ++index)
    {
        if (header.newest_event_id == std::numeric_limits<std::uint64_t>::max())
        {
            ++header.dropped_callback_count;
            continue;
        }
        const auto event_id = header.newest_event_id + 1;
        auto event = runtime.pending_events[index];
        event.structure_bytes = event_record_size;
        event.event_id = event_id;
        event.monotonic_timestamp_ns = monotonic_nanoseconds();
        const auto slot = static_cast<std::size_t>((event_id - 1) % event_capacity);
        runtime.frame->events[slot] = event;
        header.newest_event_id = event_id;
        header.oldest_event_id = event_id > event_capacity ? event_id - event_capacity + 1 : 1;
        header.published_event_count = event_id;
        if (event_id > event_capacity) ++header.event_overflow_count;
    }
    runtime.pending_event_count = 0;
}

void queue_event(event_record event) noexcept
{
    if (runtime.pending_event_count >= runtime.pending_events.size())
    {
        ++runtime.dropped_pending_events;
        return;
    }
    runtime.pending_events[runtime.pending_event_count++] = event;
}

void publish() noexcept
{
    if (runtime.frame == nullptr) return;

    begin_write();
    auto& header = runtime.frame->header;
    header.monotonic_timestamp_ns = std::max(header.monotonic_timestamp_ns, monotonic_nanoseconds());
    header.writer_state_flags = bits(writer_state::initialized)
        | (runtime.paused ? bits(writer_state::paused) : bits(writer_state::live));
    set_state(snapshot_state::game_paused, runtime.paused);
    runtime.snapshot.prefix.simulation_time_ns = runtime.simulation_time_ns;
    if (runtime.job_schedule_configuration_valid && is_available(channel_id::game_time))
    {
        runtime.configuration_validity |= bits(snapshot_validity::job_schedule);
        runtime.snapshot.job.remaining_delivery_time_minutes =
            runtime.snapshot.job.delivery_game_time_minutes
            - static_cast<std::int64_t>(runtime.snapshot.prefix.game_time_minutes);
    }
    else
    {
        runtime.configuration_validity &= ~bits(snapshot_validity::job_schedule);
    }
    header.snapshot_validity_low = compute_snapshot_validity();
    runtime.frame->snapshot = runtime.snapshot;
    publish_pending_events(header);
    end_write();
}

[[nodiscard]] bool initialize_frame() noexcept
{
    if (!QueryPerformanceFrequency(&runtime.clock_frequency)
        || !QueryPerformanceCounter(&runtime.clock_start))
        return false;
    const auto writer_session_id = create_writer_session_id();
    if (writer_session_id == 0) return false;

    begin_initialization();
    auto* const frame_bytes = reinterpret_cast<std::uint8_t*>(runtime.frame);
    constexpr auto sequence_offset = offsetof(mapping_header, sequence);
    std::memset(frame_bytes, 0, sequence_offset);
    std::memset(
        frame_bytes + sequence_offset + sizeof(runtime.frame->header.sequence),
        0,
        sizeof(*runtime.frame) - sequence_offset - sizeof(runtime.frame->header.sequence));
    auto& header = runtime.frame->header;
    header.magic_bytes = magic;
    header.major = major_version;
    header.minor = minor_version;
    header.header_bytes = header_size;
    header.frame_bytes = frame_size;
    header.snapshot_byte_offset = snapshot_offset;
    header.snapshot_bytes = snapshot_size;
    header.event_ring_byte_offset = event_ring_offset;
    header.event_bytes = event_record_size;
    header.event_slots = event_capacity;
    header.writer_session_id = writer_session_id;

    auto& snapshot = runtime.snapshot;
    snapshot = {};
    snapshot.prefix.structure_bytes = snapshot_size;
    snapshot.prefix.game = static_cast<std::uint16_t>(game_id::euro_truck_simulator_2);
    snapshot.prefix.game_telemetry_major = SCS_GET_MAJOR_VERSION(SCS_TELEMETRY_VERSION_CURRENT);
    snapshot.prefix.game_telemetry_minor = SCS_GET_MINOR_VERSION(SCS_TELEMETRY_VERSION_CURRENT);
    snapshot.prefix.profile_session_id = writer_session_id;
    runtime.configuration_validity |= bits(snapshot_validity::profile_session);
    for (std::uint32_t index = 0; index < trailer_capacity; ++index)
    {
        snapshot.trailers[index].structure_bytes = sizeof(trailer_record);
        snapshot.trailers[index].index = index;
    }
    for (auto& event : runtime.frame->events) event.structure_bytes = event_record_size;
    end_initialization();
    publish();
    return true;
}

SCSAPI_VOID on_frame_start(const scs_event_t, const void* const event_info, const scs_context_t)
{
    if (event_info == nullptr) return;
    const auto* const info = static_cast<const scs_telemetry_frame_start_t*>(event_info);
    constexpr auto scale = 1'000ULL;
    runtime.simulation_time_ns = info->simulation_time > std::numeric_limits<std::uint64_t>::max() / scale
        ? std::numeric_limits<std::uint64_t>::max()
        : info->simulation_time * scale;
}

SCSAPI_VOID on_frame_end(const scs_event_t, const void* const, const scs_context_t)
{
    publish();
}

SCSAPI_VOID on_pause_state(const scs_event_t event, const void* const, const scs_context_t)
{
    runtime.paused = event == SCS_TELEMETRY_EVENT_paused;
    publish();
}

[[nodiscard]] bool finite_float(const scs_value_t* const value, double& destination) noexcept
{
    if (value == nullptr || value->type != SCS_VALUE_TYPE_float
        || !std::isfinite(value->value_float.value)) return false;
    destination = static_cast<double>(value->value_float.value);
    return true;
}

[[nodiscard]] bool finite_nonnegative(const scs_value_t* const value, double& destination) noexcept
{
    return finite_float(value, destination) && destination >= 0;
}

[[nodiscard]] bool finite_ratio(const scs_value_t* const value, double& destination) noexcept
{
    return finite_float(value, destination) && destination >= 0 && destination <= 1;
}

[[nodiscard]] bool finite_signed_ratio(const scs_value_t* const value, double& destination) noexcept
{
    return finite_float(value, destination) && destination >= -1 && destination <= 1;
}

SCSAPI_VOID on_channel(
    const scs_string_t,
    const scs_u32_t,
    const scs_value_t* const value,
    const scs_context_t context)
{
    if (context == nullptr) return;
    const auto& registration = *static_cast<const channel_registration*>(context);
    if (value == nullptr || value->type != registration.type)
    {
        set_available(registration.id, false);
        return;
    }
    auto& snapshot = runtime.snapshot;
    double numeric{};
    bool valid = true;
    switch (registration.id)
    {
    case channel_id::game_time:
        snapshot.prefix.game_time_minutes = value->value_u32.value;
        break;
    case channel_id::speed: valid = finite_float(value, snapshot.driving.speed_metres_per_second); break;
    case channel_id::engine_rpm: valid = finite_nonnegative(value, snapshot.driving.engine_rpm); break;
    case channel_id::selected_gear: snapshot.driving.selected_gear = value->value_s32.value; break;
    case channel_id::displayed_gear: snapshot.driving.displayed_gear = value->value_s32.value; break;
    case channel_id::cruise_control:
        valid = finite_nonnegative(value, snapshot.driving.cruise_speed_metres_per_second);
        if (valid) set_state(snapshot_state::cruise_control_active, snapshot.driving.cruise_speed_metres_per_second > 0);
        break;
    case channel_id::steering: valid = finite_signed_ratio(value, snapshot.driving.steering_input); break;
    case channel_id::throttle: valid = finite_ratio(value, snapshot.driving.throttle_input); break;
    case channel_id::brake: valid = finite_ratio(value, snapshot.driving.brake_input); break;
    case channel_id::clutch: valid = finite_ratio(value, snapshot.driving.clutch_input); break;
    case channel_id::acceleration:
        valid = std::isfinite(value->value_fvector.z);
        if (valid) snapshot.driving.longitudinal_acceleration_metres_per_second_squared = -static_cast<double>(value->value_fvector.z);
        break;
    case channel_id::fuel_amount: valid = finite_nonnegative(value, snapshot.fuel.amount_litres); break;
    case channel_id::fuel_consumption:
        valid = finite_nonnegative(value, numeric);
        if (valid) snapshot.fuel.average_consumption_litres_per_metre = numeric / 1'000.0;
        break;
    case channel_id::fuel_range:
        valid = finite_nonnegative(value, numeric);
        if (valid) snapshot.fuel.estimated_range_metres = numeric * 1'000.0;
        break;
    case channel_id::adblue_amount: valid = finite_nonnegative(value, snapshot.fuel.adblue_amount_litres); break;
    case channel_id::navigation_distance: valid = finite_nonnegative(value, snapshot.navigation.remaining_distance_metres); break;
    case channel_id::navigation_time: valid = finite_nonnegative(value, snapshot.navigation.remaining_time_seconds); break;
    case channel_id::navigation_speed_limit: valid = finite_nonnegative(value, snapshot.navigation.speed_limit_metres_per_second); break;
    case channel_id::wear_engine: valid = finite_ratio(value, snapshot.wear.engine_ratio); break;
    case channel_id::wear_transmission: valid = finite_ratio(value, snapshot.wear.transmission_ratio); break;
    case channel_id::wear_cabin: valid = finite_ratio(value, snapshot.wear.cabin_ratio); break;
    case channel_id::wear_chassis: valid = finite_ratio(value, snapshot.wear.chassis_ratio); break;
    case channel_id::wear_wheels: valid = finite_ratio(value, snapshot.wear.wheels_ratio); break;
    case channel_id::parking_brake: set_state(snapshot_state::parking_brake, value->value_bool.value != 0); break;
    case channel_id::motor_brake: set_state(snapshot_state::motor_brake, value->value_bool.value != 0); break;
    case channel_id::electric_enabled: set_state(snapshot_state::electric_enabled, value->value_bool.value != 0); break;
    case channel_id::engine_enabled: set_state(snapshot_state::engine_enabled, value->value_bool.value != 0); break;
    case channel_id::left_blinker: set_state(snapshot_state::blinker_left, value->value_bool.value != 0); break;
    case channel_id::right_blinker: set_state(snapshot_state::blinker_right, value->value_bool.value != 0); break;
    case channel_id::hazard_warning: set_state(snapshot_state::hazard_warning, value->value_bool.value != 0); break;
    case channel_id::light_parking: set_state(snapshot_state::light_parking, value->value_bool.value != 0); break;
    case channel_id::light_low_beam: set_state(snapshot_state::light_low_beam, value->value_bool.value != 0); break;
    case channel_id::light_high_beam: set_state(snapshot_state::light_high_beam, value->value_bool.value != 0); break;
    case channel_id::light_beacon: set_state(snapshot_state::light_beacon, value->value_bool.value != 0); break;
    case channel_id::light_brake: set_state(snapshot_state::light_brake, value->value_bool.value != 0); break;
    case channel_id::light_reverse: set_state(snapshot_state::light_reverse, value->value_bool.value != 0); break;
    case channel_id::wipers:
        set_state(snapshot_state::wipers_active, value->value_bool.value != 0);
        snapshot.vehicle_indicators.wiper_level = value->value_bool.value != 0 ? 1 : 0;
        break;
    case channel_id::differential_lock: set_state(snapshot_state::differential_lock, value->value_bool.value != 0); break;
    case channel_id::lift_axle: set_state(snapshot_state::lift_axle, value->value_bool.value != 0); break;
    case channel_id::retarder_level:
        valid = value->value_u32.value <= static_cast<scs_u32_t>(std::numeric_limits<std::int32_t>::max());
        if (valid)
        {
            snapshot.vehicle_indicators.retarder_level = static_cast<std::int32_t>(value->value_u32.value);
            set_state(snapshot_state::retarder_active, value->value_u32.value != 0);
        }
        break;
    case channel_id::brake_air_pressure:
        valid = finite_nonnegative(value, numeric);
        if (valid) snapshot.vehicle_indicators.brake_air_pressure_pascals = numeric * pascals_per_psi;
        break;
    case channel_id::oil_pressure:
        valid = finite_nonnegative(value, numeric);
        if (valid) snapshot.vehicle_indicators.oil_pressure_pascals = numeric * pascals_per_psi;
        break;
    case channel_id::oil_temperature: valid = finite_float(value, snapshot.vehicle_indicators.oil_temperature_celsius); break;
    case channel_id::water_temperature: valid = finite_float(value, snapshot.vehicle_indicators.water_temperature_celsius); break;
    case channel_id::battery_voltage: valid = finite_float(value, snapshot.vehicle_indicators.battery_voltage); break;
    case channel_id::odometer:
        valid = finite_float(value, numeric) && numeric >= 0;
        if (valid) snapshot.odometer.truck_odometer_metres = numeric * 1'000.0;
        break;
    case channel_id::job_cargo_damage: valid = finite_ratio(value, snapshot.job.cargo_damage_ratio); break;
    case channel_id::world_placement:
    {
        // All six values are accepted or rejected together: half a placement
        // would put the truck at a position it never had.
        const auto& placement = value->value_dplacement;
        valid = std::isfinite(placement.position.x)
            && std::isfinite(placement.position.y)
            && std::isfinite(placement.position.z)
            && std::isfinite(placement.orientation.heading)
            && std::isfinite(placement.orientation.pitch)
            && std::isfinite(placement.orientation.roll);
        if (valid)
        {
            snapshot.world.position_x_metres = placement.position.x;
            snapshot.world.position_y_metres = placement.position.y;
            snapshot.world.position_z_metres = placement.position.z;
            snapshot.world.heading_turns = placement.orientation.heading;
            snapshot.world.pitch_turns = placement.orientation.pitch;
            snapshot.world.roll_turns = placement.orientation.roll;
        }
        break;
    }
    case channel_id::rest_stop: snapshot.world.rest_stop_minutes = value->value_s32.value; break;
    }
    set_available(registration.id, valid);
}

void update_trailer_count() noexcept;

SCSAPI_VOID on_trailer_channel(
    const scs_string_t,
    const scs_u32_t,
    const scs_value_t* const value,
    const scs_context_t context)
{
    if (context == nullptr) return;
    const auto& registration = *static_cast<const trailer_channel_context*>(context);
    if (registration.index >= trailer_capacity) return;
    auto& trailer = runtime.snapshot.trailers[registration.index];
    double numeric{};
    switch (registration.id)
    {
    case trailer_channel_id::connected:
        if (value == nullptr || value->type != SCS_VALUE_TYPE_bool)
        {
            trailer.validity &= ~bits(trailer_validity::attachment_state);
            return;
        }
        else
        {
            const auto connected = value->value_bool.value != 0;
            if (connected) trailer.state |= bits(trailer_state::attached);
            else trailer.state &= ~bits(trailer_state::attached);
            trailer.validity |= bits(trailer_validity::attachment_state);
            update_trailer_count();
            break;
        }
    case trailer_channel_id::cargo_damage:
        if (finite_ratio(value, numeric))
        {
            trailer.cargo_damage_ratio = numeric;
            trailer.validity |= bits(trailer_validity::cargo_damage);
        }
        else trailer.validity &= ~bits(trailer_validity::cargo_damage);
        break;
    case trailer_channel_id::wear_body:
        if (finite_ratio(value, numeric))
        {
            trailer.body_wear_ratio = numeric;
            trailer.validity |= bits(trailer_validity::wear_body);
        }
        else trailer.validity &= ~bits(trailer_validity::wear_body);
        break;
    case trailer_channel_id::wear_chassis:
        if (finite_ratio(value, numeric))
        {
            trailer.chassis_wear_ratio = numeric;
            trailer.validity |= bits(trailer_validity::wear_chassis);
        }
        else trailer.validity &= ~bits(trailer_validity::wear_chassis);
        break;
    case trailer_channel_id::wear_wheels:
        if (finite_ratio(value, numeric))
        {
            trailer.wheels_wear_ratio = numeric;
            trailer.validity |= bits(trailer_validity::wear_wheels);
        }
        else trailer.validity &= ~bits(trailer_validity::wear_wheels);
        break;
    }
}

[[nodiscard]] const scs_named_value_t* find_attribute(
    const scs_named_value_t* attributes,
    const char* const name) noexcept
{
    if (attributes == nullptr || name == nullptr) return nullptr;
    for (auto value = attributes; value->name != nullptr; ++value)
    {
        if (std::strcmp(value->name, name) == 0) return value;
    }
    return nullptr;
}

[[nodiscard]] const char* string_attribute(
    const scs_named_value_t* attributes,
    const char* const name) noexcept
{
    const auto* const value = find_attribute(attributes, name);
    return value != nullptr && value->value.type == SCS_VALUE_TYPE_string
        ? value->value.value_string.value
        : nullptr;
}

[[nodiscard]] bool float_attribute(
    const scs_named_value_t* attributes,
    const char* const name,
    double& destination) noexcept
{
    const auto* const value = find_attribute(attributes, name);
    if (value == nullptr || value->value.type != SCS_VALUE_TYPE_float
        || !std::isfinite(value->value.value_float.value)) return false;
    destination = static_cast<double>(value->value.value_float.value);
    return true;
}

[[nodiscard]] bool integer_attribute(
    const scs_named_value_t* attributes,
    const char* const name,
    std::int64_t& destination) noexcept
{
    const auto* const value = find_attribute(attributes, name);
    if (value == nullptr) return false;
    if (value->value.type == SCS_VALUE_TYPE_s64)
    {
        destination = value->value.value_s64.value;
        return true;
    }
    if (value->value.type == SCS_VALUE_TYPE_u64
        && value->value.value_u64.value <= static_cast<scs_u64_t>(std::numeric_limits<std::int64_t>::max()))
    {
        destination = static_cast<std::int64_t>(value->value.value_u64.value);
        return true;
    }
    if (value->value.type == SCS_VALUE_TYPE_u32)
    {
        destination = value->value.value_u32.value;
        return true;
    }
    if (value->value.type == SCS_VALUE_TYPE_s32)
    {
        destination = value->value.value_s32.value;
        return true;
    }
    return false;
}

void update_trailer_count() noexcept
{
    std::uint32_t count{};
    bool attached{};
    for (std::uint32_t index = 0; index < trailer_capacity; ++index)
    {
        const auto& trailer = runtime.snapshot.trailers[index];
        const auto present = (trailer.validity & bits(trailer_validity::present)) != 0;
        if (present) count = index + 1;
        attached = attached
            || (present && (trailer.state & bits(trailer_state::attached)) != 0);
    }
    runtime.snapshot.prefix.trailer_count = count;
    set_state(snapshot_state::trailer_attached, attached);
    runtime.configuration_validity |= bits(snapshot_validity::trailer_list);
}

void update_truck_configuration(const scs_named_value_t* const attributes) noexcept
{
    runtime.configuration_validity &= ~(
        bits(snapshot_validity::truck_identity)
        | bits(snapshot_validity::fuel_capacity));
    runtime.engine_rpm_limit_valid = false;
    runtime.adblue_capacity_valid = false;
    auto& snapshot = runtime.snapshot;
    write_utf8(snapshot.truck_id, string_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_id));
    write_utf8(snapshot.truck_make, string_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_brand));
    write_utf8(snapshot.truck_model, string_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_name));
    write_utf8(snapshot.truck_license_plate, string_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_license_plate));
    if (attributes != nullptr && attributes->name != nullptr)
        runtime.configuration_validity |= bits(snapshot_validity::truck_identity);
    if (float_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_fuel_capacity, snapshot.fuel.capacity_litres)
        && snapshot.fuel.capacity_litres >= 0)
        runtime.configuration_validity |= bits(snapshot_validity::fuel_capacity);
    runtime.adblue_capacity_valid = float_attribute(
        attributes,
        SCS_TELEMETRY_CONFIG_ATTRIBUTE_adblue_capacity,
        snapshot.fuel.adblue_capacity_litres)
        && snapshot.fuel.adblue_capacity_litres >= 0;
    runtime.engine_rpm_limit_valid = float_attribute(
        attributes,
        SCS_TELEMETRY_CONFIG_ATTRIBUTE_rpm_limit,
        snapshot.driving.engine_rpm_max)
        && snapshot.driving.engine_rpm_max >= 0;
}

void update_job_configuration(const scs_named_value_t* const attributes) noexcept
{
    runtime.configuration_validity &= ~(
        bits(snapshot_validity::job_identity)
        | bits(snapshot_validity::job_schedule)
        | bits(snapshot_validity::job_economics));
    runtime.cargo_configuration_valid = false;
    runtime.job_schedule_configuration_valid = false;
    const auto active = attributes != nullptr && attributes->name != nullptr;
    set_state(snapshot_state::job_active, active);
    auto& snapshot = runtime.snapshot;
    write_utf8(snapshot.cargo_name, string_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_cargo));
    write_utf8(snapshot.source_city, string_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_source_city));
    write_utf8(snapshot.source_company, string_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_source_company));
    write_utf8(snapshot.destination_city, string_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_destination_city));
    write_utf8(snapshot.destination_company, string_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_destination_company));
    // An observed empty job configuration explicitly means no job, not unknown data.
    runtime.configuration_validity |= bits(snapshot_validity::job_identity);
    if (!active) return;
    double numeric{};
    const auto cargo_mass = float_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_cargo_mass, numeric)
        && numeric >= 0;
    if (cargo_mass) snapshot.job.cargo_mass_kilograms = numeric;
    runtime.cargo_configuration_valid = cargo_mass
        && (snapshot.cargo_name.flags & static_cast<std::uint16_t>(utf8_flags::valid)) != 0;
    std::int64_t integer{};
    const auto income = integer_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_income, integer) && integer >= 0;
    if (income)
    {
        snapshot.job.income = static_cast<std::uint64_t>(integer);
        runtime.configuration_validity |= bits(snapshot_validity::job_economics);
    }
    const auto planned = integer_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_planned_distance_km, integer)
        && integer >= 0;
    if (planned)
    {
        snapshot.job.planned_distance_metres = static_cast<double>(integer) * 1'000.0;
        snapshot.navigation.planned_distance_metres = snapshot.job.planned_distance_metres;
    }
    const auto delivery = integer_attribute(attributes, SCS_TELEMETRY_CONFIG_ATTRIBUTE_delivery_time, integer);
    if (delivery) snapshot.job.delivery_game_time_minutes = integer;
    if (planned && delivery)
    {
        runtime.job_schedule_configuration_valid = true;
    }
}

[[nodiscard]] bool trailer_index_from_config(const char* const id, std::uint32_t& index) noexcept
{
    if (id == nullptr) return false;
    constexpr std::string_view prefix{"trailer."};
    const std::string_view value{id};
    if (!value.starts_with(prefix) || value.size() != prefix.size() + 1) return false;
    const auto digit = value.back();
    if (digit < '0' || digit > '9') return false;
    index = static_cast<std::uint32_t>(digit - '0');
    return index < trailer_capacity;
}

void update_trailer_configuration(
    const char* const id,
    const scs_named_value_t* const attributes) noexcept
{
    std::uint32_t index{};
    if (!trailer_index_from_config(id, index)) return;
    auto& trailer = runtime.snapshot.trailers[index];
    const auto attachment = trailer.validity & bits(trailer_validity::attachment_state);
    const auto attachment_state = trailer.state;
    trailer = {};
    trailer.structure_bytes = sizeof(trailer_record);
    trailer.index = index;
    trailer.validity = attachment;
    trailer.state = attachment_state;
    if (attributes != nullptr && attributes->name != nullptr)
    {
        trailer.validity |= bits(trailer_validity::present);
        const auto write = [&trailer, attributes](auto& field, const char* const name, const trailer_validity validity) noexcept {
            write_utf8(field, string_attribute(attributes, name));
            if ((field.flags & static_cast<std::uint16_t>(utf8_flags::valid)) != 0)
                trailer.validity |= bits(validity);
        };
        write(trailer.id, SCS_TELEMETRY_CONFIG_ATTRIBUTE_id, trailer_validity::identity);
        write(trailer.brand, SCS_TELEMETRY_CONFIG_ATTRIBUTE_brand, trailer_validity::brand);
        write(trailer.model, SCS_TELEMETRY_CONFIG_ATTRIBUTE_name, trailer_validity::model);
        write(trailer.license_plate, SCS_TELEMETRY_CONFIG_ATTRIBUTE_license_plate, trailer_validity::license_plate);
        write(trailer.license_country, SCS_TELEMETRY_CONFIG_ATTRIBUTE_license_plate_country, trailer_validity::license_country);
        write(trailer.cargo_accessory_id, SCS_TELEMETRY_CONFIG_ATTRIBUTE_cargo_accessory_id, trailer_validity::cargo_accessory);
    }
    update_trailer_count();
}

SCSAPI_VOID on_configuration(
    const scs_event_t,
    const void* const event_info,
    const scs_context_t)
{
    if (event_info == nullptr) return;
    const auto& configuration = *static_cast<const scs_telemetry_configuration_t*>(event_info);
    if (configuration.id == nullptr) return;
    if (std::strcmp(configuration.id, SCS_TELEMETRY_CONFIG_truck) == 0)
        update_truck_configuration(configuration.attributes);
    else if (std::strcmp(configuration.id, SCS_TELEMETRY_CONFIG_job) == 0)
        update_job_configuration(configuration.attributes);
    else
        update_trailer_configuration(configuration.id, configuration.attributes);
}

SCSAPI_VOID on_gameplay(
    const scs_event_t,
    const void* const event_info,
    const scs_context_t)
{
    if (event_info == nullptr) return;
    const auto& gameplay = *static_cast<const scs_telemetry_gameplay_event_t*>(event_info);
    if (gameplay.id == nullptr) return;
    event_record event{};
    if (std::strcmp(gameplay.id, SCS_TELEMETRY_GAMEPLAY_EVENT_job_delivered) == 0)
        event.type = static_cast<std::uint16_t>(event_type::job_delivered);
    else if (std::strcmp(gameplay.id, SCS_TELEMETRY_GAMEPLAY_EVENT_job_cancelled) == 0)
        event.type = static_cast<std::uint16_t>(event_type::job_cancelled);
    else
        return;
    if (is_available(channel_id::game_time))
    {
        event.game_time_minutes = static_cast<std::int64_t>(runtime.snapshot.prefix.game_time_minutes);
        event.validity |= bits(event_validity::game_time);
    }
    std::int64_t integer{};
    if (event.type == static_cast<std::uint16_t>(event_type::job_delivered))
    {
        if (integer_attribute(gameplay.attributes, SCS_TELEMETRY_GAMEPLAY_EVENT_ATTRIBUTE_revenue, integer))
        {
            event.integer_0 = integer;
            event.validity |= bits(event_validity::integer_0);
        }
        if (integer_attribute(gameplay.attributes, SCS_TELEMETRY_GAMEPLAY_EVENT_ATTRIBUTE_earned_xp, integer))
        {
            event.integer_1 = integer;
            event.validity |= bits(event_validity::integer_1);
        }
        if (float_attribute(gameplay.attributes, SCS_TELEMETRY_GAMEPLAY_EVENT_ATTRIBUTE_cargo_damage, event.real_0)
            && event.real_0 >= 0 && event.real_0 <= 1)
            event.validity |= bits(event_validity::real_0);
        if (float_attribute(gameplay.attributes, SCS_TELEMETRY_GAMEPLAY_EVENT_ATTRIBUTE_distance_km, event.real_1)
            && event.real_1 >= 0)
        {
            event.real_1 *= 1'000.0;
            event.validity |= bits(event_validity::real_1);
        }
    }
    else if (integer_attribute(gameplay.attributes, SCS_TELEMETRY_GAMEPLAY_EVENT_ATTRIBUTE_cancel_penalty, integer))
    {
        event.integer_0 = integer;
        event.validity |= bits(event_validity::integer_0);
    }
    queue_event(event);
}

[[nodiscard]] bool register_callbacks(const scs_telemetry_init_params_v101_t& params) noexcept
{
    const auto register_event = params.register_for_event;
    const auto register_channel = params.register_for_channel;
    if (register_event == nullptr || register_channel == nullptr) return false;
    if (register_event(SCS_TELEMETRY_EVENT_frame_start, on_frame_start, nullptr) != SCS_RESULT_ok
        || register_event(SCS_TELEMETRY_EVENT_frame_end, on_frame_end, nullptr) != SCS_RESULT_ok
        || register_event(SCS_TELEMETRY_EVENT_paused, on_pause_state, nullptr) != SCS_RESULT_ok
        || register_event(SCS_TELEMETRY_EVENT_started, on_pause_state, nullptr) != SCS_RESULT_ok
        || register_event(SCS_TELEMETRY_EVENT_configuration, on_configuration, nullptr) != SCS_RESULT_ok
        || register_event(SCS_TELEMETRY_EVENT_gameplay, on_gameplay, nullptr) != SCS_RESULT_ok)
        return false;

    constexpr auto flags = SCS_TELEMETRY_CHANNEL_FLAG_each_frame
        | SCS_TELEMETRY_CHANNEL_FLAG_no_value;
    for (const auto& registration : channel_registrations)
    {
        if (register_channel(
                registration.name,
                SCS_U32_NIL,
                registration.type,
                flags,
                on_channel,
                const_cast<channel_registration*>(&registration)) != SCS_RESULT_ok)
            return false;
    }

    for (const auto& registration : optional_channel_registrations)
    {
        // A refused optional channel simply never becomes available.
        static_cast<void>(register_channel(
            registration.name,
            SCS_U32_NIL,
            registration.type,
            flags,
            on_channel,
            const_cast<channel_registration*>(&registration)));
    }

    if (register_channel(
            SCS_TELEMETRY_TRAILER_CHANNEL_connected,
            SCS_U32_NIL,
            SCS_VALUE_TYPE_bool,
            flags,
            on_trailer_channel,
            &legacy_connected_context) != SCS_RESULT_ok)
        return false;

    for (std::uint32_t index = 0; index < trailer_capacity; ++index)
    {
        for (std::size_t channel = 0; channel < trailer_channel_registrations.size(); ++channel)
        {
            const auto registration_index = (index * trailer_channel_registrations.size()) + channel;
            const auto& registration = trailer_channel_registrations[channel];
            auto& context = trailer_channel_contexts[registration_index];
            auto& name = trailer_channel_names[registration_index];
            context = {registration.id, index};
            if (!write_indexed_trailer_channel_name(name, registration.base_name, index)) return false;
            if (register_channel(
                    name.data(),
                    SCS_U32_NIL,
                    registration.type,
                    flags,
                    on_trailer_channel,
                    &context) != SCS_RESULT_ok)
                return false;
        }
    }
    return true;
}
} // namespace

SCSAPI_RESULT scs_telemetry_init(
    const scs_u32_t version,
    const scs_telemetry_init_params_t* const params)
{
    if (version != SCS_TELEMETRY_VERSION_CURRENT) return SCS_RESULT_unsupported;
    if (params == nullptr) return SCS_RESULT_invalid_parameter;

    const auto* const version_params = static_cast<const scs_telemetry_init_params_v101_t*>(params);
    if (version_params->common.game_id == nullptr
        || std::string_view{version_params->common.game_id} != SCS_GAME_ID_EUT2)
        return SCS_RESULT_unsupported;

    close_mapping();
    runtime = {};
    runtime.paused = true;
    if (!create_mapping() || !initialize_frame() || !register_callbacks(*version_params))
    {
        close_mapping();
        runtime = {};
        return SCS_RESULT_generic_error;
    }
    return SCS_RESULT_ok;
}

SCSAPI_VOID scs_telemetry_shutdown(void)
{
    if (runtime.frame != nullptr)
    {
        begin_write();
        runtime.frame->header.writer_state_flags = bits(writer_state::shutting_down);
        runtime.frame->header.monotonic_timestamp_ns = std::max(
            runtime.frame->header.monotonic_timestamp_ns,
            monotonic_nanoseconds());
        end_write();
    }
    close_mapping();
    runtime = {};
}
