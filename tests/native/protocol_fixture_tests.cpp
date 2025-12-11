#include "protocol_fixture_codec.hpp"

#include <filesystem>

int main()
{
    const auto suite = haulcue::tests::load_fixture_suite(
        std::filesystem::path{HAULCUE_PROTOCOL_FIXTURE_DIR});
    return haulcue::tests::verify_fixture_suite(suite) ? 0 : 1;
}
