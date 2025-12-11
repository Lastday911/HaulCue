#include <haulcue/telemetry_v1.hpp>

#include <cstddef>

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

int main() noexcept
{
    return 0;
}
