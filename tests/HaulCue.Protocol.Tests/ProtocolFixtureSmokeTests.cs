using HaulCue.Telemetry;

namespace HaulCue.Protocol.Tests;

public sealed class ProtocolFixtureSmokeTests
{
    [Fact]
    public void Deterministic_random_short_frames_never_expose_a_partial_snapshot()
    {
        var random = new Random(20260906);
        for (var index = 0; index < 512; index++)
        {
            var bytes = new byte[random.Next(0, 64)];
            random.NextBytes(bytes);
            var result = ProtocolFrameReader.Read(bytes);
            Assert.NotNull(result.Error);
            Assert.Null(result.Snapshot);
        }
    }

    [Fact]
    public void Fixed_byte_fixture_produces_a_defined_error()
    {
        var fixturePath = Path.Combine(
            AppContext.BaseDirectory,
            "fixtures",
            "protocol",
            "truncated-frame.hex");
        var bytes = Convert.FromHexString(File.ReadAllText(fixturePath).Trim());

        var result = ProtocolFrameReader.Read(bytes);

        Assert.Equal(ProtocolReadError.FrameTooShort, result.Error);
        Assert.Null(result.Snapshot);
    }
}
