#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <type_traits>

namespace haulcue::protocol::v1
{
inline constexpr wchar_t mapping_name[] = L"Local\\HaulCue.Telemetry.v1";
inline constexpr std::array<std::uint8_t, 8> magic = {'H', 'A', 'U', 'L', 'C', 'U', 'E', 0};

inline constexpr std::uint16_t major_version = 1;
inline constexpr std::uint16_t minor_version = 1;
inline constexpr std::uint32_t header_size = 256;
inline constexpr std::uint32_t snapshot_offset = 256;
inline constexpr std::uint32_t snapshot_size = 8192;
inline constexpr std::uint32_t event_ring_offset = 8448;
inline constexpr std::uint32_t event_record_size = 256;
inline constexpr std::uint32_t event_capacity = 64;
inline constexpr std::uint32_t frame_size = 24832;
inline constexpr std::uint32_t trailer_capacity = 10;
inline constexpr std::uint32_t minimum_identity_prefix_size = 40;
inline constexpr std::uint32_t minimum_compatible_header_size = header_size;
inline constexpr std::uint32_t minimum_compatible_snapshot_size = snapshot_size;
inline constexpr std::uint32_t minimum_compatible_event_record_size = event_record_size;

enum class utf8_flags : std::uint16_t
{
    none = 0,
    valid = 1U << 0U,
    truncated = 1U << 1U,
};

enum class game_id : std::uint16_t
{
    unknown = 0,
    euro_truck_simulator_2 = 1,
};

enum class writer_state : std::uint64_t
{
    none = 0,
    initialized = 1ULL << 0U,
    live = 1ULL << 1U,
    paused = 1ULL << 2U,
    shutting_down = 1ULL << 3U,
    sdk_version_incompatible = 1ULL << 4U,
    unsupported_game = 1ULL << 5U,
};

enum class snapshot_validity : std::uint64_t
{
    none = 0,
    game_identity = 1ULL << 0U,
    game_time = 1ULL << 1U,
    speed = 1ULL << 2U,
    engine_rpm = 1ULL << 3U,
    gear = 1ULL << 4U,
    cruise_control = 1ULL << 5U,
    driving_inputs = 1ULL << 6U,
    acceleration = 1ULL << 7U,
    fuel_amount = 1ULL << 8U,
    fuel_capacity = 1ULL << 9U,
    fuel_consumption = 1ULL << 10U,
    fuel_range = 1ULL << 11U,
    adblue = 1ULL << 12U,
    navigation_distance = 1ULL << 13U,
    navigation_time = 1ULL << 14U,
    navigation_speed_limit = 1ULL << 15U,
    job_identity = 1ULL << 16U,
    job_schedule = 1ULL << 17U,
    job_economics = 1ULL << 18U,
    cargo = 1ULL << 19U,
    wear_engine = 1ULL << 20U,
    wear_transmission = 1ULL << 21U,
    wear_cabin = 1ULL << 22U,
    wear_chassis = 1ULL << 23U,
    wear_wheels = 1ULL << 24U,
    state_flags = 1ULL << 25U,
    vehicle_indicators = 1ULL << 26U,
    truck_odometer = 1ULL << 27U,
    truck_identity = 1ULL << 28U,
    profile_session = 1ULL << 29U,
    trailer_list = 1ULL << 30U,
    world_placement = 1ULL << 31U,
    rest_stop = 1ULL << 32U,
};

enum class snapshot_state : std::uint64_t
{
    none = 0,
    game_paused = 1ULL << 0U,
    job_active = 1ULL << 1U,
    engine_enabled = 1ULL << 2U,
    electric_enabled = 1ULL << 3U,
    cruise_control_active = 1ULL << 4U,
    parking_brake = 1ULL << 5U,
    motor_brake = 1ULL << 6U,
    retarder_active = 1ULL << 7U,
    wipers_active = 1ULL << 8U,
    light_parking = 1ULL << 9U,
    light_low_beam = 1ULL << 10U,
    light_high_beam = 1ULL << 11U,
    light_beacon = 1ULL << 12U,
    light_brake = 1ULL << 13U,
    light_reverse = 1ULL << 14U,
    blinker_left = 1ULL << 15U,
    blinker_right = 1ULL << 16U,
    hazard_warning = 1ULL << 17U,
    differential_lock = 1ULL << 18U,
    lift_axle = 1ULL << 19U,
    trailer_attached = 1ULL << 20U,
};

enum class trailer_validity : std::uint64_t
{
    none = 0,
    present = 1ULL << 0U,
    attachment_state = 1ULL << 1U,
    wear_body = 1ULL << 2U,
    wear_chassis = 1ULL << 3U,
    wear_wheels = 1ULL << 4U,
    cargo_damage = 1ULL << 5U,
    identity = 1ULL << 6U,
    brand = 1ULL << 7U,
    model = 1ULL << 8U,
    license_plate = 1ULL << 9U,
    license_country = 1ULL << 10U,
    cargo_accessory = 1ULL << 11U,
};

enum class trailer_state : std::uint64_t
{
    none = 0,
    attached = 1ULL << 0U,
};

enum class event_type : std::uint16_t
{
    none = 0,
    job_started = 1,
    job_delivered = 2,
    job_cancelled = 3,
    job_failed = 4,
    trailer_connected = 5,
    trailer_disconnected = 6,
};

enum class event_validity : std::uint64_t
{
    none = 0,
    game_time = 1ULL << 0U,
    integer_0 = 1ULL << 1U,
    integer_1 = 1ULL << 2U,
    real_0 = 1ULL << 3U,
    real_1 = 1ULL << 4U,
    trailer_index = 1ULL << 5U,
    reason_code = 1ULL << 6U,
    text = 1ULL << 7U,
};

#pragma pack(push, 1)
struct utf8_long final
{
    std::uint16_t byte_length;
    std::uint16_t flags;
    std::array<std::uint8_t, 128> bytes;
};

struct utf8_short final
{
    std::uint16_t byte_length;
    std::uint16_t flags;
    std::array<std::uint8_t, 64> bytes;
};

struct mapping_header final
{
    std::array<std::uint8_t, 8> magic_bytes;
    std::uint16_t major;
    std::uint16_t minor;
    std::uint32_t header_bytes;
    std::uint32_t frame_bytes;
    std::uint32_t snapshot_byte_offset;
    std::uint32_t snapshot_bytes;
    std::uint32_t event_ring_byte_offset;
    std::uint32_t event_bytes;
    std::uint32_t event_slots;
    alignas(8) std::uint64_t sequence;
    std::uint64_t writer_session_id;
    std::uint64_t monotonic_timestamp_ns;
    std::uint64_t newest_event_id;
    std::uint64_t oldest_event_id;
    std::uint64_t published_event_count;
    std::uint64_t event_overflow_count;
    std::uint64_t writer_error_count;
    std::uint64_t sdk_version_mismatch_count;
    std::uint64_t unsupported_game_count;
    std::uint64_t dropped_callback_count;
    std::uint64_t writer_state_flags;
    std::uint64_t snapshot_validity_low;
    std::uint64_t snapshot_validity_high;
    std::array<std::uint8_t, 104> reserved;
};

struct snapshot_prefix final
{
    std::uint32_t structure_bytes;
    std::uint16_t game;
    std::uint16_t game_telemetry_major;
    std::uint16_t game_telemetry_minor;
    std::uint16_t reserved_0;
    std::uint32_t trailer_count;
    std::uint64_t game_time_minutes;
    std::uint64_t simulation_time_ns;
    std::array<std::uint8_t, 16> reserved_1;
    std::uint64_t state_low;
    std::uint64_t state_high;
    std::uint64_t profile_session_id;
    std::array<std::uint8_t, 56> reserved;
};

struct driving_block final
{
    double speed_metres_per_second;
    double engine_rpm;
    double engine_rpm_max;
    double cruise_speed_metres_per_second;
    std::int32_t selected_gear;
    std::int32_t displayed_gear;
    double steering_input;
    double throttle_input;
    double brake_input;
    double clutch_input;
    double longitudinal_acceleration_metres_per_second_squared;
    std::array<std::uint8_t, 48> reserved;
};

struct fuel_block final
{
    double amount_litres;
    double capacity_litres;
    double average_consumption_litres_per_metre;
    double estimated_range_metres;
    double adblue_amount_litres;
    double adblue_capacity_litres;
    std::array<std::uint8_t, 16> reserved;
};

struct navigation_block final
{
    double remaining_distance_metres;
    double remaining_time_seconds;
    double speed_limit_metres_per_second;
    double planned_distance_metres;
    std::array<std::uint8_t, 32> reserved;
};

struct job_block final
{
    std::uint64_t income;
    double planned_distance_metres;
    double cargo_mass_kilograms;
    double cargo_damage_ratio;
    std::int64_t reserved_start_game_time_minutes;
    std::int64_t delivery_game_time_minutes;
    std::int64_t remaining_delivery_time_minutes;
    std::uint64_t reserved_flags;
    std::array<std::uint8_t, 64> reserved;
};

struct wear_block final
{
    double engine_ratio;
    double transmission_ratio;
    double cabin_ratio;
    double chassis_ratio;
    double wheels_ratio;
    std::array<std::uint8_t, 24> reserved;
};

struct vehicle_indicators_block final
{
    std::uint64_t reserved_flags_0;
    std::uint64_t reserved_flags_1;
    std::int32_t wiper_level;
    std::int32_t retarder_level;
    double brake_air_pressure_pascals;
    double oil_pressure_pascals;
    double oil_temperature_celsius;
    double water_temperature_celsius;
    double battery_voltage;
    std::array<std::uint8_t, 64> reserved;
};

struct odometer_block final
{
    double truck_odometer_metres;
    std::array<std::uint8_t, 56> reserved;
};

struct world_block final
{
    double position_x_metres;
    double position_y_metres;
    double position_z_metres;
    float heading_turns;
    float pitch_turns;
    float roll_turns;
    std::int32_t rest_stop_minutes;
    std::array<std::uint8_t, 24> reserved;
};

struct trailer_record final
{
    std::uint32_t structure_bytes;
    std::uint32_t index;
    std::uint64_t validity;
    std::uint64_t state;
    std::uint32_t reserved_wheel_count;
    std::uint32_t reserved_0;
    double body_wear_ratio;
    double chassis_wear_ratio;
    double wheels_wear_ratio;
    double cargo_damage_ratio;
    std::array<std::uint8_t, 32> reserved_1;
    utf8_short id;
    utf8_short brand;
    utf8_short model;
    utf8_short license_plate;
    utf8_short license_country;
    utf8_short cargo_accessory_id;
    std::array<std::uint8_t, 8> reserved_2;
};

struct telemetry_snapshot final
{
    snapshot_prefix prefix;
    driving_block driving;
    fuel_block fuel;
    navigation_block navigation;
    job_block job;
    wear_block wear;
    vehicle_indicators_block vehicle_indicators;
    odometer_block odometer;
    utf8_long truck_id;
    utf8_long truck_make;
    utf8_long truck_model;
    utf8_long truck_license_plate;
    utf8_long cargo_name;
    utf8_long source_city;
    utf8_long source_company;
    utf8_long destination_city;
    utf8_long destination_company;
    std::array<std::uint8_t, 92> reserved_before_trailers;
    std::array<trailer_record, trailer_capacity> trailers;
    world_block world;
    std::array<std::uint8_t, 960> reserved_tail;
};

struct event_record final
{
    std::uint32_t structure_bytes;
    std::uint16_t type;
    std::uint16_t flags;
    std::uint64_t event_id;
    std::uint64_t monotonic_timestamp_ns;
    std::int64_t game_time_minutes;
    std::uint64_t validity;
    std::int64_t integer_0;
    std::int64_t integer_1;
    double real_0;
    double real_1;
    std::int32_t trailer_index;
    std::uint32_t reason_code;
    utf8_long text;
    std::array<std::uint8_t, 44> reserved;
};

struct telemetry_frame final
{
    mapping_header header;
    telemetry_snapshot snapshot;
    std::array<event_record, event_capacity> events;
};
#pragma pack(pop)

static_assert(std::is_standard_layout_v<mapping_header>);
static_assert(sizeof(utf8_long) == 132);
static_assert(sizeof(utf8_short) == 68);
static_assert(sizeof(mapping_header) == header_size);
static_assert(offsetof(mapping_header, magic_bytes) == 0);
static_assert(offsetof(mapping_header, major) == 8);
static_assert(offsetof(mapping_header, minor) == 10);
static_assert(offsetof(mapping_header, header_bytes) == 12);
static_assert(offsetof(mapping_header, frame_bytes) == 16);
static_assert(offsetof(mapping_header, snapshot_byte_offset) == 20);
static_assert(offsetof(mapping_header, snapshot_bytes) == 24);
static_assert(offsetof(mapping_header, event_ring_byte_offset) == 28);
static_assert(offsetof(mapping_header, event_bytes) == 32);
static_assert(offsetof(mapping_header, event_slots) == 36);
static_assert(offsetof(mapping_header, sequence) == 40);
static_assert(offsetof(mapping_header, writer_session_id) == 48);
static_assert(offsetof(mapping_header, monotonic_timestamp_ns) == 56);
static_assert(offsetof(mapping_header, newest_event_id) == 64);
static_assert(offsetof(mapping_header, oldest_event_id) == 72);
static_assert(offsetof(mapping_header, published_event_count) == 80);
static_assert(offsetof(mapping_header, event_overflow_count) == 88);
static_assert(offsetof(mapping_header, writer_error_count) == 96);
static_assert(offsetof(mapping_header, sdk_version_mismatch_count) == 104);
static_assert(offsetof(mapping_header, unsupported_game_count) == 112);
static_assert(offsetof(mapping_header, dropped_callback_count) == 120);
static_assert(offsetof(mapping_header, writer_state_flags) == 128);
static_assert(offsetof(mapping_header, snapshot_validity_low) == 136);
static_assert(offsetof(mapping_header, snapshot_validity_high) == 144);
static_assert(offsetof(mapping_header, reserved) == 152);
static_assert(sizeof(snapshot_prefix) == 128);
static_assert(offsetof(snapshot_prefix, structure_bytes) == 0);
static_assert(offsetof(snapshot_prefix, game) == 4);
static_assert(offsetof(snapshot_prefix, game_telemetry_major) == 6);
static_assert(offsetof(snapshot_prefix, game_telemetry_minor) == 8);
static_assert(offsetof(snapshot_prefix, trailer_count) == 12);
static_assert(offsetof(snapshot_prefix, game_time_minutes) == 16);
static_assert(offsetof(snapshot_prefix, simulation_time_ns) == 24);
static_assert(offsetof(snapshot_prefix, reserved_1) == 32);
static_assert(offsetof(snapshot_prefix, state_low) == 48);
static_assert(offsetof(snapshot_prefix, state_high) == 56);
static_assert(offsetof(snapshot_prefix, profile_session_id) == 64);
static_assert(sizeof(driving_block) == 128);
static_assert(offsetof(driving_block, speed_metres_per_second) == 0);
static_assert(offsetof(driving_block, engine_rpm) == 8);
static_assert(offsetof(driving_block, engine_rpm_max) == 16);
static_assert(offsetof(driving_block, cruise_speed_metres_per_second) == 24);
static_assert(offsetof(driving_block, selected_gear) == 32);
static_assert(offsetof(driving_block, displayed_gear) == 36);
static_assert(offsetof(driving_block, steering_input) == 40);
static_assert(offsetof(driving_block, throttle_input) == 48);
static_assert(offsetof(driving_block, brake_input) == 56);
static_assert(offsetof(driving_block, clutch_input) == 64);
static_assert(offsetof(driving_block, longitudinal_acceleration_metres_per_second_squared) == 72);
static_assert(sizeof(fuel_block) == 64);
static_assert(offsetof(fuel_block, amount_litres) == 0);
static_assert(offsetof(fuel_block, capacity_litres) == 8);
static_assert(offsetof(fuel_block, average_consumption_litres_per_metre) == 16);
static_assert(offsetof(fuel_block, estimated_range_metres) == 24);
static_assert(offsetof(fuel_block, adblue_amount_litres) == 32);
static_assert(offsetof(fuel_block, adblue_capacity_litres) == 40);
static_assert(sizeof(navigation_block) == 64);
static_assert(offsetof(navigation_block, remaining_distance_metres) == 0);
static_assert(offsetof(navigation_block, remaining_time_seconds) == 8);
static_assert(offsetof(navigation_block, speed_limit_metres_per_second) == 16);
static_assert(offsetof(navigation_block, planned_distance_metres) == 24);
static_assert(sizeof(job_block) == 128);
static_assert(offsetof(job_block, income) == 0);
static_assert(offsetof(job_block, planned_distance_metres) == 8);
static_assert(offsetof(job_block, cargo_mass_kilograms) == 16);
static_assert(offsetof(job_block, cargo_damage_ratio) == 24);
static_assert(offsetof(job_block, reserved_start_game_time_minutes) == 32);
static_assert(offsetof(job_block, delivery_game_time_minutes) == 40);
static_assert(offsetof(job_block, remaining_delivery_time_minutes) == 48);
static_assert(offsetof(job_block, reserved_flags) == 56);
static_assert(sizeof(wear_block) == 64);
static_assert(offsetof(wear_block, engine_ratio) == 0);
static_assert(offsetof(wear_block, transmission_ratio) == 8);
static_assert(offsetof(wear_block, cabin_ratio) == 16);
static_assert(offsetof(wear_block, chassis_ratio) == 24);
static_assert(offsetof(wear_block, wheels_ratio) == 32);
static_assert(sizeof(vehicle_indicators_block) == 128);
static_assert(offsetof(vehicle_indicators_block, reserved_flags_0) == 0);
static_assert(offsetof(vehicle_indicators_block, reserved_flags_1) == 8);
static_assert(offsetof(vehicle_indicators_block, wiper_level) == 16);
static_assert(offsetof(vehicle_indicators_block, retarder_level) == 20);
static_assert(offsetof(vehicle_indicators_block, brake_air_pressure_pascals) == 24);
static_assert(offsetof(vehicle_indicators_block, oil_pressure_pascals) == 32);
static_assert(offsetof(vehicle_indicators_block, oil_temperature_celsius) == 40);
static_assert(offsetof(vehicle_indicators_block, water_temperature_celsius) == 48);
static_assert(offsetof(vehicle_indicators_block, battery_voltage) == 56);
static_assert(sizeof(odometer_block) == 64);
static_assert(offsetof(odometer_block, truck_odometer_metres) == 0);
static_assert(sizeof(world_block) == 64);
static_assert(offsetof(world_block, position_x_metres) == 0);
static_assert(offsetof(world_block, position_y_metres) == 8);
static_assert(offsetof(world_block, position_z_metres) == 16);
static_assert(offsetof(world_block, heading_turns) == 24);
static_assert(offsetof(world_block, pitch_turns) == 28);
static_assert(offsetof(world_block, roll_turns) == 32);
static_assert(offsetof(world_block, rest_stop_minutes) == 36);
static_assert(offsetof(world_block, reserved) == 40);
static_assert(sizeof(trailer_record) == 512);
static_assert(offsetof(trailer_record, structure_bytes) == 0);
static_assert(offsetof(trailer_record, index) == 4);
static_assert(offsetof(trailer_record, validity) == 8);
static_assert(offsetof(trailer_record, state) == 16);
static_assert(offsetof(trailer_record, reserved_wheel_count) == 24);
static_assert(offsetof(trailer_record, body_wear_ratio) == 32);
static_assert(offsetof(trailer_record, chassis_wear_ratio) == 40);
static_assert(offsetof(trailer_record, wheels_wear_ratio) == 48);
static_assert(offsetof(trailer_record, cargo_damage_ratio) == 56);
static_assert(offsetof(trailer_record, id) == 96);
static_assert(offsetof(trailer_record, brand) == 164);
static_assert(offsetof(trailer_record, model) == 232);
static_assert(offsetof(trailer_record, license_plate) == 300);
static_assert(offsetof(trailer_record, license_country) == 368);
static_assert(offsetof(trailer_record, cargo_accessory_id) == 436);
static_assert(offsetof(telemetry_snapshot, driving) == 128);
static_assert(offsetof(telemetry_snapshot, fuel) == 256);
static_assert(offsetof(telemetry_snapshot, navigation) == 320);
static_assert(offsetof(telemetry_snapshot, job) == 384);
static_assert(offsetof(telemetry_snapshot, wear) == 512);
static_assert(offsetof(telemetry_snapshot, vehicle_indicators) == 576);
static_assert(offsetof(telemetry_snapshot, odometer) == 704);
static_assert(offsetof(telemetry_snapshot, truck_id) == 768);
static_assert(offsetof(telemetry_snapshot, trailers) == 2048);
static_assert(offsetof(telemetry_snapshot, world) == 7168);
static_assert(offsetof(telemetry_snapshot, reserved_tail) == 7232);
static_assert(sizeof(telemetry_snapshot) == snapshot_size);
static_assert(sizeof(event_record) == event_record_size);
static_assert(offsetof(event_record, structure_bytes) == 0);
static_assert(offsetof(event_record, type) == 4);
static_assert(offsetof(event_record, flags) == 6);
static_assert(offsetof(event_record, event_id) == 8);
static_assert(offsetof(event_record, monotonic_timestamp_ns) == 16);
static_assert(offsetof(event_record, game_time_minutes) == 24);
static_assert(offsetof(event_record, validity) == 32);
static_assert(offsetof(event_record, integer_0) == 40);
static_assert(offsetof(event_record, integer_1) == 48);
static_assert(offsetof(event_record, real_0) == 56);
static_assert(offsetof(event_record, real_1) == 64);
static_assert(offsetof(event_record, trailer_index) == 72);
static_assert(offsetof(event_record, reason_code) == 76);
static_assert(offsetof(event_record, text) == 80);
static_assert(offsetof(telemetry_frame, snapshot) == snapshot_offset);
static_assert(offsetof(telemetry_frame, events) == event_ring_offset);
static_assert(sizeof(telemetry_frame) == frame_size);
} // namespace haulcue::protocol::v1
