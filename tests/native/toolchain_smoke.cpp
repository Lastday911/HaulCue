#include <cstddef>

#if !defined(_WIN64)
#error "The HaulCue native toolchain smoke test requires Windows x64."
#endif

static_assert(__cplusplus >= 202002L);

namespace
{
consteval std::size_t required_pointer_size()
{
    return 8U;
}
}

static_assert(sizeof(void*) == required_pointer_size());

int main() noexcept
{
    return 0;
}
