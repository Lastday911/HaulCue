#pragma once

#include <haulcue/telemetry_v1.hpp>

#include <windows.h>
#include <bcrypt.h>

#include <algorithm>
#include <array>
#include <bit>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iterator>
#include <optional>
#include <span>
#include <sstream>
#include <stdexcept>
#include <string>
#include <string_view>
#include <unordered_map>
#include <utility>
#include <vector>

namespace haulcue::tests
{
static_assert(std::endian::native == std::endian::little);
namespace protocol = haulcue::protocol::v1;

enum class fixture_error
{
    ok,
    frame_too_short,
    invalid_magic,
    unsupported_major,
    updating,
    sequence_changed,
    unsafe_layout,
    event_gap,
};

struct fixture
{
    std::string name;
    std::vector<std::uint8_t> bytes;
    fixture_error expected;
    std::uint64_t sequence_after_copy;
};

struct fixture_suite
{
    int protocol_major{};
    int protocol_minor{};
    std::vector<fixture> fixtures;

    [[nodiscard]] const fixture& at(const std::string_view name) const
    {
        const auto match = std::ranges::find_if(fixtures, [name](const fixture& item) { return item.name == name; });
        if (match == fixtures.end())
        {
            throw std::runtime_error{"Fixture not found."};
        }
        return *match;
    }
};

struct read_result
{
    fixture_error error{fixture_error::ok};
    std::optional<double> speed_metres_per_second;
    std::optional<std::string> cargo_name;
    std::optional<std::string> destination_city;
    std::optional<std::string> trailer_id;
    bool destination_city_truncated{};
    std::vector<std::uint64_t> event_ids;
    std::optional<std::array<double, 3>> world_position;
    std::optional<std::array<float, 3>> world_orientation;
    std::optional<std::int32_t> rest_stop_minutes;
};

template <typename value_type>
[[nodiscard]] value_type read_scalar(const std::span<const std::uint8_t> bytes, const std::size_t offset)
{
    value_type value{};
    std::memcpy(&value, bytes.data() + offset, sizeof(value));
    return value;
}

template <typename value_type>
void write_scalar(const std::span<std::uint8_t> bytes, const std::size_t offset, const value_type value)
{
    std::memcpy(bytes.data() + offset, &value, sizeof(value));
}

inline void write_utf8(
    const std::span<std::uint8_t> bytes,
    const std::size_t offset,
    const std::span<const std::uint8_t> text,
    const bool truncated)
{
    write_scalar<std::uint16_t>(bytes, offset, static_cast<std::uint16_t>(text.size()));
    write_scalar<std::uint16_t>(bytes, offset + 2, static_cast<std::uint16_t>(truncated ? 3 : 1));
    std::ranges::copy(text, bytes.begin() + static_cast<std::ptrdiff_t>(offset + 4));
}

[[nodiscard]] inline bool valid_utf8(const std::span<const std::uint8_t> text)
{
    std::size_t index{};
    while (index < text.size())
    {
        const auto first = text[index];
        if (first <= 0x7f)
        {
            ++index;
            continue;
        }
        std::size_t count{};
        std::uint32_t code_point{};
        if (first >= 0xc2 && first <= 0xdf) { count = 2; code_point = first & 0x1fU; }
        else if (first >= 0xe0 && first <= 0xef) { count = 3; code_point = first & 0x0fU; }
        else if (first >= 0xf0 && first <= 0xf4) { count = 4; code_point = first & 0x07U; }
        else { return false; }
        if (index + count > text.size()) { return false; }
        for (std::size_t continuation = 1; continuation < count; ++continuation)
        {
            const auto byte = text[index + continuation];
            if ((byte & 0xc0U) != 0x80U) { return false; }
            code_point = (code_point << 6U) | (byte & 0x3fU);
        }
        if ((count == 3 && code_point < 0x800U) || (count == 4 && code_point < 0x10000U)
            || (code_point >= 0xd800U && code_point <= 0xdfffU) || code_point > 0x10ffffU)
        {
            return false;
        }
        index += count;
    }
    return true;
}

[[nodiscard]] inline std::pair<std::optional<std::string>, bool> read_utf8(
    const std::span<const std::uint8_t> bytes,
    const std::size_t offset,
    const std::size_t capacity)
{
    const auto length = read_scalar<std::uint16_t>(bytes, offset);
    const auto flags = read_scalar<std::uint16_t>(bytes, offset + 2);
    if ((flags & ~3U) != 0U || (flags & 1U) == 0U || length > capacity)
    {
        return {std::nullopt, false};
    }
    const auto payload = bytes.subspan(offset + 4, length);
    if (!valid_utf8(payload)) { return {std::nullopt, false}; }
    return {std::string{reinterpret_cast<const char*>(payload.data()), payload.size()}, (flags & 2U) != 0U};
}

[[nodiscard]] inline bool safe_layout(const std::span<const std::uint8_t> frame, const std::uint16_t minor)
{
    const auto header = read_scalar<std::uint32_t>(frame, 12);
    const auto total = read_scalar<std::uint32_t>(frame, 16);
    const auto snapshot_offset_value = read_scalar<std::uint32_t>(frame, 20);
    const auto snapshot = read_scalar<std::uint32_t>(frame, 24);
    const auto event_offset = read_scalar<std::uint32_t>(frame, 28);
    const auto event_size = read_scalar<std::uint32_t>(frame, 32);
    const auto capacity = read_scalar<std::uint32_t>(frame, 36);
    const auto snapshot_end = static_cast<std::uint64_t>(snapshot_offset_value) + snapshot;
    const auto event_end = static_cast<std::uint64_t>(event_offset)
        + (static_cast<std::uint64_t>(event_size) * capacity);
    const bool minimums = total <= frame.size() && header <= total && snapshot_offset_value >= header
        && event_offset >= snapshot_offset_value && header >= protocol::header_size
        && snapshot >= protocol::snapshot_size && event_size >= protocol::event_record_size
        && capacity >= protocol::event_capacity
        && snapshot_end <= event_offset && event_end <= total;
    if (!minimums) { return false; }
    return minor > protocol::minor_version || (header == protocol::header_size && total == protocol::frame_size
        && snapshot_offset_value == protocol::snapshot_offset && snapshot == protocol::snapshot_size
        && event_offset == protocol::event_ring_offset && event_size == protocol::event_record_size
        && capacity == protocol::event_capacity);
}

[[nodiscard]] inline read_result read_fixture(
    const std::span<const std::uint8_t> frame,
    const std::uint64_t sequence_after_copy)
{
    if (frame.size() < protocol::minimum_identity_prefix_size) return {fixture_error::frame_too_short};
    constexpr std::array<std::uint8_t, 8> magic{'H', 'A', 'U', 'L', 'C', 'U', 'E', 0};
    if (!std::ranges::equal(frame.first(magic.size()), magic)) return {fixture_error::invalid_magic};
    const auto major = read_scalar<std::uint16_t>(frame, 8);
    const auto minor = read_scalar<std::uint16_t>(frame, 10);
    if (major != protocol::major_version) return {fixture_error::unsupported_major};
    constexpr auto sequence_offset = offsetof(protocol::mapping_header, sequence);
    if (frame.size() < sequence_offset + sizeof(std::uint64_t)) return {fixture_error::frame_too_short};
    const auto sequence = read_scalar<std::uint64_t>(frame, sequence_offset);
    if ((sequence & 1U) != 0U) return {fixture_error::updating};
    if (sequence != sequence_after_copy) return {fixture_error::sequence_changed};
    if (!safe_layout(frame, minor)) return {fixture_error::unsafe_layout};

    read_result result{};
    const auto oldest = read_scalar<std::uint64_t>(frame, offsetof(protocol::mapping_header, oldest_event_id));
    const auto newest = read_scalar<std::uint64_t>(frame, offsetof(protocol::mapping_header, newest_event_id));
    const auto snapshot_base = read_scalar<std::uint32_t>(frame, offsetof(protocol::mapping_header, snapshot_byte_offset));
    const auto event_base = read_scalar<std::uint32_t>(frame, offsetof(protocol::mapping_header, event_ring_byte_offset));
    const auto event_size = read_scalar<std::uint32_t>(frame, offsetof(protocol::mapping_header, event_bytes));
    const auto event_count = read_scalar<std::uint32_t>(frame, offsetof(protocol::mapping_header, event_slots));
    const auto snapshot_structure = read_scalar<std::uint32_t>(frame, snapshot_base);
    const auto announced_snapshot_size = read_scalar<std::uint32_t>(frame, offsetof(protocol::mapping_header, snapshot_bytes));
    if ((minor <= protocol::minor_version && snapshot_structure != protocol::snapshot_size)
        || snapshot_structure < protocol::snapshot_size || snapshot_structure > announced_snapshot_size)
        return {fixture_error::unsafe_layout};
    const auto trailer_count = read_scalar<std::uint32_t>(frame,
        snapshot_base + offsetof(protocol::telemetry_snapshot, prefix) + offsetof(protocol::snapshot_prefix, trailer_count));
    if (trailer_count > protocol::trailer_capacity) return {fixture_error::unsafe_layout};
    if (trailer_count > 0)
    {
        const auto first_trailer = snapshot_base + offsetof(protocol::telemetry_snapshot, trailers);
        if (read_scalar<std::uint32_t>(frame, first_trailer) != sizeof(protocol::trailer_record))
            return {fixture_error::unsafe_layout};
    }
    if (newest != 0)
    {
        if (oldest == 0 || newest < oldest || newest - oldest >= event_count)
            return {fixture_error::event_gap};
        for (auto expected = oldest; ; ++expected)
        {
            const auto slot = (expected - 1) % event_count;
            const auto offset = event_base + (slot * event_size);
            const auto event_structure = read_scalar<std::uint32_t>(frame, offset);
            if ((minor <= protocol::minor_version && event_structure != protocol::event_record_size)
                || event_structure < protocol::event_record_size || event_structure > event_size)
                return {fixture_error::unsafe_layout};
            if (read_scalar<std::uint64_t>(frame, offset + offsetof(protocol::event_record, event_id)) != expected)
                return {fixture_error::event_gap};
            result.event_ids.push_back(expected);
            if (expected == newest) break;
        }
    }
    const auto validity = read_scalar<std::uint64_t>(frame, offsetof(protocol::mapping_header, snapshot_validity_low));
    if ((validity & (1ULL << 2U)) != 0)
    {
        result.speed_metres_per_second = read_scalar<double>(
            frame, snapshot_base + offsetof(protocol::telemetry_snapshot, driving)
                + offsetof(protocol::driving_block, speed_metres_per_second));
    }
    const auto cargo = (validity & (1ULL << 19U)) != 0
        ? read_utf8(frame, snapshot_base + offsetof(protocol::telemetry_snapshot, cargo_name), 128)
        : std::pair<std::optional<std::string>, bool>{std::nullopt, false};
    const auto destination = (validity & (1ULL << 16U)) != 0
        ? read_utf8(frame, snapshot_base + offsetof(protocol::telemetry_snapshot, destination_city), 128)
        : std::pair<std::optional<std::string>, bool>{std::nullopt, false};
    result.cargo_name = cargo.first;
    result.destination_city = destination.first;
    result.destination_city_truncated = destination.second;
    if ((validity & (1ULL << 30U)) != 0 && trailer_count > 0)
    {
        const auto trailer_offset = snapshot_base + offsetof(protocol::telemetry_snapshot, trailers);
        const auto trailer_validity = read_scalar<std::uint64_t>(frame,
            trailer_offset + offsetof(protocol::trailer_record, validity));
        constexpr auto required_trailer_bits = (1ULL << 0U) | (1ULL << 6U);
        if ((trailer_validity & required_trailer_bits) == required_trailer_bits)
            result.trailer_id = read_utf8(frame, trailer_offset + offsetof(protocol::trailer_record, id), 64).first;
    }
    // Bits 31 and 32 were reserved in 1.0, so a minor 0 frame never carries them.
    const auto world = snapshot_base + offsetof(protocol::telemetry_snapshot, world);
    if (minor >= 1 && (validity & (1ULL << 31U)) != 0)
    {
        result.world_position = std::array{
            read_scalar<double>(frame, world + offsetof(protocol::world_block, position_x_metres)),
            read_scalar<double>(frame, world + offsetof(protocol::world_block, position_y_metres)),
            read_scalar<double>(frame, world + offsetof(protocol::world_block, position_z_metres))};
        result.world_orientation = std::array{
            read_scalar<float>(frame, world + offsetof(protocol::world_block, heading_turns)),
            read_scalar<float>(frame, world + offsetof(protocol::world_block, pitch_turns)),
            read_scalar<float>(frame, world + offsetof(protocol::world_block, roll_turns))};
    }
    if (minor >= 1 && (validity & (1ULL << 32U)) != 0)
        result.rest_stop_minutes = read_scalar<std::int32_t>(
            frame, world + offsetof(protocol::world_block, rest_stop_minutes));
    return result;
}

[[nodiscard]] inline std::vector<std::uint8_t> write_happy_path()
{
    std::vector<std::uint8_t> frame(protocol::frame_size);
    const auto bytes = std::span<std::uint8_t>{frame};
    constexpr std::array<std::uint8_t, 8> magic{'H', 'A', 'U', 'L', 'C', 'U', 'E', 0};
    std::ranges::copy(magic, bytes.begin());
    write_scalar<std::uint16_t>(bytes, 8, 1); write_scalar<std::uint16_t>(bytes, 10, 1);
    write_scalar<std::uint32_t>(bytes, 12, 256); write_scalar<std::uint32_t>(bytes, 16, 24'832);
    write_scalar<std::uint32_t>(bytes, 20, 256); write_scalar<std::uint32_t>(bytes, 24, 8'192);
    write_scalar<std::uint32_t>(bytes, 28, 8'448); write_scalar<std::uint32_t>(bytes, 32, 256);
    write_scalar<std::uint32_t>(bytes, 36, 64); write_scalar<std::uint64_t>(bytes, 40, 42);
    write_scalar<std::uint64_t>(bytes, 48, 0x1122334455667788ULL);
    write_scalar<std::uint64_t>(bytes, 56, 5'000'000'000ULL);
    write_scalar<std::uint64_t>(bytes, 64, 66); write_scalar<std::uint64_t>(bytes, 72, 3);
    write_scalar<std::uint64_t>(bytes, 80, 66); write_scalar<std::uint64_t>(bytes, 88, 2);
    write_scalar<std::uint64_t>(bytes, 128, 3);
    write_scalar<std::uint64_t>(bytes, 136,
        (1ULL << 0U) | (1ULL << 2U) | (1ULL << 16U) | (1ULL << 19U) | (1ULL << 30U)
            | (1ULL << 31U) | (1ULL << 32U));

    constexpr auto snapshot = protocol::snapshot_offset;
    write_scalar<std::uint32_t>(bytes, snapshot, 8'192); write_scalar<std::uint16_t>(bytes, snapshot + 4, 1);
    write_scalar<std::uint16_t>(bytes, snapshot + 6, 1); write_scalar<std::uint16_t>(bytes, snapshot + 8, 0);
    write_scalar<std::uint32_t>(bytes, snapshot + 12, 1); write_scalar<std::uint64_t>(bytes, snapshot + 16, 12'345);
    write_scalar<std::uint64_t>(bytes, snapshot + 48, (1ULL << 1U) | (1ULL << 20U));
    write_scalar<std::uint64_t>(bytes, snapshot + 64, 0x8877665544332211ULL);
    write_scalar<double>(bytes, snapshot + 128, 22.5);
    constexpr std::array<std::uint8_t, 18> cargo_bytes{0x4d, 0xc3, 0xbc, 0x6e, 0x63, 0x68, 0x65, 0x6e, 0x20,
        0xe2, 0x86, 0x92, 0x20, 0x4b, 0xc3, 0xb6, 0x6c, 0x6e};
    write_utf8(bytes, snapshot + 1'296, cargo_bytes, false);
    std::vector<std::uint8_t> destination(127, static_cast<std::uint8_t>('Z'));
    write_utf8(bytes, snapshot + 1'692, destination, true);
    constexpr auto world = snapshot + 7'168;
    write_scalar<double>(bytes, world, -12'345.5); write_scalar<double>(bytes, world + 8, 87.25);
    write_scalar<double>(bytes, world + 16, 6'789.125); write_scalar<float>(bytes, world + 24, 0.25F);
    write_scalar<float>(bytes, world + 28, -0.03125F); write_scalar<float>(bytes, world + 32, 0.015625F);
    write_scalar<std::int32_t>(bytes, world + 36, 437);
    constexpr std::array<std::uint8_t, 10> trailer_bytes{0x74, 0x72, 0x61, 0x69, 0x6c, 0x65, 0x72, 0x2d, 0xc3, 0xa4};
    const auto trailer = snapshot + 2'048;
    write_scalar<std::uint32_t>(bytes, trailer, 512); write_scalar<std::uint32_t>(bytes, trailer + 4, 0);
    write_scalar<std::uint64_t>(bytes, trailer + 8, 67); write_scalar<std::uint64_t>(bytes, trailer + 16, 1);
    write_utf8(bytes, trailer + 96, trailer_bytes, false);

    for (std::uint64_t event_id = 3; event_id <= 66; ++event_id)
    {
        const auto slot = (event_id - 1) % 64;
        const auto event = protocol::event_ring_offset + (slot * 256);
        write_scalar<std::uint32_t>(bytes, event, 256);
        write_scalar<std::uint16_t>(bytes, event + 4, event_id == 65 ? 2 : event_id == 66 ? 5 : 1);
        write_scalar<std::uint64_t>(bytes, event + 8, event_id);
        write_scalar<std::uint64_t>(bytes, event + 16, event_id * 1'000'000);
        write_scalar<std::int64_t>(bytes, event + 24, 12'000 + static_cast<std::int64_t>(event_id));
        write_scalar<std::int32_t>(bytes, event + 72, event_id == 66 ? 0 : -1);
        if (event_id == 65) write_utf8(bytes, event + 80, cargo_bytes, false);
        if (event_id == 66) write_utf8(bytes, event + 80, trailer_bytes, false);
    }
    return frame;
}

[[nodiscard]] inline std::string sha256(const std::span<const std::uint8_t> bytes)
{
    BCRYPT_ALG_HANDLE algorithm{};
    BCRYPT_HASH_HANDLE hash{};
    std::array<std::uint8_t, 32> digest{};
    if (BCryptOpenAlgorithmProvider(&algorithm, BCRYPT_SHA256_ALGORITHM, nullptr, 0) < 0)
        throw std::runtime_error{"Could not open SHA-256 provider."};
    if (BCryptCreateHash(algorithm, &hash, nullptr, 0, nullptr, 0, 0) < 0)
    {
        BCryptCloseAlgorithmProvider(algorithm, 0);
        throw std::runtime_error{"Could not create SHA-256 hash."};
    }
    const auto input_size = static_cast<ULONG>(bytes.size());
    const auto hash_status = BCryptHashData(hash, const_cast<PUCHAR>(bytes.data()), input_size, 0);
    const auto finish_status = hash_status < 0
        ? hash_status
        : BCryptFinishHash(hash, digest.data(), static_cast<ULONG>(digest.size()), 0);
    BCryptDestroyHash(hash);
    BCryptCloseAlgorithmProvider(algorithm, 0);
    if (finish_status < 0) throw std::runtime_error{"Could not compute SHA-256 hash."};

    constexpr char hex[] = "0123456789abcdef";
    std::string result;
    result.reserve(digest.size() * 2);
    for (const auto byte : digest)
    {
        result.push_back(hex[byte >> 4U]);
        result.push_back(hex[byte & 0x0fU]);
    }
    return result;
}

[[nodiscard]] inline std::vector<std::string> split(const std::string_view value, const char delimiter)
{
    std::vector<std::string> parts;
    std::size_t start{};
    while (start <= value.size())
    {
        const auto end = value.find(delimiter, start);
        parts.emplace_back(value.substr(start, end == std::string_view::npos ? value.size() - start : end - start));
        if (end == std::string_view::npos) break;
        start = end + 1;
    }
    return parts;
}

[[nodiscard]] inline fixture_error parse_error(const std::string_view value)
{
    static const std::unordered_map<std::string_view, fixture_error> values{
        {"Ok", fixture_error::ok}, {"FrameTooShort", fixture_error::frame_too_short},
        {"InvalidMagic", fixture_error::invalid_magic}, {"UnsupportedMajor", fixture_error::unsupported_major},
        {"Updating", fixture_error::updating}, {"SequenceChanged", fixture_error::sequence_changed},
        {"UnsafeLayout", fixture_error::unsafe_layout}, {"EventGap", fixture_error::event_gap},
    };
    return values.at(value);
}

[[nodiscard]] inline fixture_suite load_fixture_suite(const std::filesystem::path& root)
{
    std::ifstream manifest{root / "manifest.txt"};
    if (!manifest) throw std::runtime_error{"Fixture manifest not found."};
    fixture_suite suite{};
    bool digest_declared{};
    bool schema_declared{};
    std::string line;
    while (std::getline(manifest, line))
    {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line == "fixture_schema=1") schema_declared = true;
        else if (line.starts_with("protocol_major=")) suite.protocol_major = std::stoi(line.substr(15));
        else if (line.starts_with("protocol_minor=")) suite.protocol_minor = std::stoi(line.substr(15));
        else if (line == "digest=sha256") digest_declared = true;
        else if (!line.empty() && line[0] != '#' && line.find('|') != std::string::npos && !line.starts_with("name|"))
        {
            const auto parts = split(line, '|');
            if (parts.size() != 5) throw std::runtime_error{"Malformed fixture manifest row."};
            std::ifstream input{root / parts[1], std::ios::binary};
            if (!input.is_open()) throw std::runtime_error{"Fixture file not found."};
            std::vector<std::uint8_t> bytes{std::istreambuf_iterator<char>{input}, std::istreambuf_iterator<char>{}};
            if (input.bad() || sha256(bytes) != parts[4]) throw std::runtime_error{"Fixture file or digest is invalid."};
            const auto expected = parse_error(parts[2]);
            const auto sequence = std::stoull(parts[3]);
            suite.fixtures.push_back({parts[0], std::move(bytes), expected, sequence});
        }
    }
    if (!schema_declared || !digest_declared || suite.protocol_major != protocol::major_version
        || suite.protocol_minor != protocol::minor_version)
        throw std::runtime_error{"Fixture protocol decision does not match implementation."};
    return suite;
}

[[nodiscard]] inline bool verify_fixture_suite(const fixture_suite& suite)
{
    if (write_happy_path() != suite.at("happy-path").bytes) return false;
    for (const auto& item : suite.fixtures)
    {
        const auto result = read_fixture(item.bytes, item.sequence_after_copy);
        if (result.error != item.expected) return false;
    }
    const auto happy = read_fixture(suite.at("happy-path").bytes, 42);
    if (happy.error != fixture_error::ok || happy.speed_metres_per_second != 22.5
        || happy.cargo_name != std::optional<std::string>{"M\xC3\xBCnchen \xE2\x86\x92 K\xC3\xB6ln"}
        || happy.destination_city != std::optional<std::string>{std::string(127, 'Z')}
        || !happy.destination_city_truncated || happy.event_ids.size() != 64
        || happy.event_ids.front() != 3 || happy.event_ids.back() != 66)
        return false;
    if (happy.world_position != std::optional{std::array{-12'345.5, 87.25, 6'789.125}}
        || happy.world_orientation != std::optional{std::array{0.25F, -0.03125F, 0.015625F}}
        || happy.rest_stop_minutes != std::optional<std::int32_t>{437})
        return false;
    const auto legacy = read_fixture(suite.at("legacy-minor-0").bytes, 42);
    if (legacy.error != fixture_error::ok || legacy.speed_metres_per_second != 22.5
        || legacy.world_position.has_value() || legacy.world_orientation.has_value()
        || legacy.rest_stop_minutes.has_value())
        return false;
    const auto invalid_utf8 = read_fixture(suite.at("invalid-utf8").bytes, 42);
    const std::array<std::string_view, 4> invalid_long_utf8{
        "invalid-utf8", "invalid-utf8-length", "invalid-utf8-flags", "invalid-utf8-truncated-without-valid"};
    for (const auto name : invalid_long_utf8)
    {
        const auto invalid = read_fixture(suite.at(name).bytes, 42);
        if (invalid.error != fixture_error::ok || invalid.cargo_name.has_value()
            || invalid.speed_metres_per_second != 22.5)
            return false;
    }
    const auto invalid_short = read_fixture(suite.at("invalid-short-utf8").bytes, 42);
    const auto missing_validity = read_fixture(suite.at("missing-value-validity").bytes, 42);
    const auto missing_trailer_presence = read_fixture(suite.at("missing-trailer-presence").bytes, 42);
    const auto max_event = read_fixture(suite.at("event-id-max").bytes, 42);
    return invalid_utf8.error == fixture_error::ok && !invalid_utf8.cargo_name.has_value()
        && invalid_utf8.speed_metres_per_second == 22.5 && invalid_utf8.event_ids.size() == 64
        && invalid_short.error == fixture_error::ok && !invalid_short.trailer_id.has_value()
        && invalid_short.cargo_name == std::optional<std::string>{"M\xC3\xBCnchen \xE2\x86\x92 K\xC3\xB6ln"}
        && missing_validity.error == fixture_error::ok && !missing_validity.speed_metres_per_second.has_value()
        && !missing_validity.world_position.has_value() && !missing_validity.rest_stop_minutes.has_value()
        && !missing_validity.destination_city.has_value()
        && missing_trailer_presence.error == fixture_error::ok && !missing_trailer_presence.trailer_id.has_value()
        && max_event.error == fixture_error::ok && max_event.event_ids.size() == 1
        && max_event.event_ids.front() == UINT64_MAX;
}
}
