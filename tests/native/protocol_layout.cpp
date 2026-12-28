#include <haulcue/telemetry_v1.hpp>

#include <cstddef>
#include <cstdint>

using namespace haulcue::protocol::v1;

static_assert(header_size == 256);
static_assert(snapshot_offset == 256);
static_assert(snapshot_size == 8192);
static_assert(event_ring_offset == 8448);
static_assert(event_record_size == 256);
static_assert(event_capacity == 64);
static_assert(frame_size == 24832);
static_assert(offsetof(mapping_header, writer_error_count) == 96);
static_assert(offsetof(mapping_header, sdk_version_mismatch_count) == 104);
static_assert(offsetof(mapping_header, unsupported_game_count) == 112);
static_assert(offsetof(mapping_header, dropped_callback_count) == 120);
static_assert(offsetof(mapping_header, snapshot_validity_low) == 136);
static_assert(offsetof(mapping_header, snapshot_validity_high) == 144);
static_assert(major_version == 1);
static_assert(minor_version == 1);
static_assert(offsetof(telemetry_snapshot, trailers) + (sizeof(trailer_record) * trailer_capacity) == 7168);
static_assert(offsetof(telemetry_snapshot, world) == 7168);
static_assert(sizeof(world_block) == 64);
static_assert(offsetof(world_block, heading_turns) == 24);
static_assert(offsetof(world_block, rest_stop_minutes) == 36);
static_assert(static_cast<std::uint64_t>(snapshot_validity::world_placement) == 1ULL << 31U);
static_assert(static_cast<std::uint64_t>(snapshot_validity::rest_stop) == 1ULL << 32U);

int main() noexcept
{
    return 0;
}
