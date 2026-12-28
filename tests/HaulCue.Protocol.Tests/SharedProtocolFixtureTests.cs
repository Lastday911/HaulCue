using HaulCue.Telemetry.Protocol;

namespace HaulCue.Protocol.Tests;

public sealed class SharedProtocolFixtureTests
{
    [Fact]
    public void Managed_codec_reads_and_writes_the_shared_versioned_byte_fixtures()
    {
        var suite = ProtocolFixtureSuite.Load();

        Assert.Equal((1, 1), suite.ProtocolVersion);
        Assert.Equal(suite["happy-path"].Bytes, ProtocolFixtureCodec.WriteHappyPath());

        foreach (var fixture in suite)
        {
            var result = ProtocolFixtureCodec.Read(
                fixture.Bytes,
                fixture.SequenceAfterCopy);

            Assert.Equal(fixture.ExpectedResult, result.Error);
        }
    }

    [Fact]
    public void Happy_path_preserves_utf8_truncation_and_ordered_event_ring()
    {
        var fixture = ProtocolFixtureSuite.Load()["happy-path"];

        var result = ProtocolFixtureCodec.Read(fixture.Bytes, fixture.SequenceAfterCopy);

        Assert.Null(result.Error);
        Assert.Equal(22.5, result.SpeedMetresPerSecond);
        Assert.Equal("München → Köln", result.CargoName);
        Assert.True(result.DestinationCityTruncated);
        Assert.Equal(new string('Z', 127), result.DestinationCity);
        Assert.Equal(Enumerable.Range(3, 64).Select(value => (ulong)value), result.EventIds);
    }

    [Fact]
    public void Happy_path_carries_the_world_block_added_by_minor_1()
    {
        var fixture = ProtocolFixtureSuite.Load()["happy-path"];

        var result = ProtocolFixtureCodec.Read(fixture.Bytes, fixture.SequenceAfterCopy);

        Assert.Null(result.Error);
        Assert.Equal((-12_345.5, 87.25, 6_789.125), result.WorldPosition);
        Assert.Equal((0.25f, -0.03125f, 0.015625f), result.WorldOrientation);
        Assert.Equal(437, result.RestStopMinutes);
    }

    [Fact]
    public void A_frame_from_a_1_0_writer_stays_readable_and_has_no_world_block()
    {
        var fixture = ProtocolFixtureSuite.Load()["legacy-minor-0"];

        var result = ProtocolFixtureCodec.Read(fixture.Bytes, fixture.SequenceAfterCopy);

        Assert.Null(result.Error);
        Assert.Equal(0, fixture.Bytes[TelemetryProtocolV1.HeaderMinorOffset]);
        Assert.Equal(22.5, result.SpeedMetresPerSecond);
        Assert.Equal("München → Köln", result.CargoName);
        Assert.Null(result.WorldPosition);
        Assert.Null(result.WorldOrientation);
        Assert.Null(result.RestStopMinutes);
    }

    [Fact]
    public void Invalid_utf8_invalidates_only_its_text_field()
    {
        var fixture = ProtocolFixtureSuite.Load()["invalid-utf8"];

        var result = ProtocolFixtureCodec.Read(fixture.Bytes, fixture.SequenceAfterCopy);

        Assert.Null(result.Error);
        Assert.Null(result.CargoName);
        Assert.Equal(22.5, result.SpeedMetresPerSecond);
        Assert.Equal(Enumerable.Range(3, 64).Select(value => (ulong)value), result.EventIds);
    }

    [Fact]
    public void Maximum_event_id_is_read_once_without_counter_wrap()
    {
        var fixture = ProtocolFixtureSuite.Load()["event-id-max"];

        var result = ProtocolFixtureCodec.Read(fixture.Bytes, fixture.SequenceAfterCopy);

        Assert.Null(result.Error);
        Assert.Equal([ulong.MaxValue], result.EventIds);
    }

    [Theory]
    [InlineData("invalid-utf8")]
    [InlineData("invalid-utf8-length")]
    [InlineData("invalid-utf8-flags")]
    [InlineData("invalid-utf8-truncated-without-valid")]
    public void Invalid_long_utf8_metadata_invalidates_only_that_field(string fixtureName)
    {
        var fixture = ProtocolFixtureSuite.Load()[fixtureName];

        var result = ProtocolFixtureCodec.Read(fixture.Bytes, fixture.SequenceAfterCopy);

        Assert.Null(result.Error);
        Assert.Null(result.CargoName);
        Assert.Equal(22.5, result.SpeedMetresPerSecond);
    }

    [Fact]
    public void Invalid_short_utf8_invalidates_only_the_trailer_id()
    {
        var fixture = ProtocolFixtureSuite.Load()["invalid-short-utf8"];

        var result = ProtocolFixtureCodec.Read(fixture.Bytes, fixture.SequenceAfterCopy);

        Assert.Null(result.Error);
        Assert.Null(result.TrailerId);
        Assert.Equal("München → Köln", result.CargoName);
    }

    [Fact]
    public void Values_without_validity_bits_are_not_exposed()
    {
        var fixture = ProtocolFixtureSuite.Load()["missing-value-validity"];

        var result = ProtocolFixtureCodec.Read(fixture.Bytes, fixture.SequenceAfterCopy);

        Assert.Null(result.Error);
        Assert.Null(result.SpeedMetresPerSecond);
        Assert.Null(result.DestinationCity);
        Assert.Null(result.WorldPosition);
        Assert.Null(result.RestStopMinutes);
        Assert.Equal("München → Köln", result.CargoName);
    }

    [Fact]
    public void Trailer_without_presence_bit_does_not_expose_its_id()
    {
        var fixture = ProtocolFixtureSuite.Load()["missing-trailer-presence"];

        var result = ProtocolFixtureCodec.Read(fixture.Bytes, fixture.SequenceAfterCopy);

        Assert.Null(result.Error);
        Assert.Null(result.TrailerId);
    }
}
