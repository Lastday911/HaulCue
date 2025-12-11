using System.Buffers.Binary;
using System.Collections;
using System.Security.Cryptography;
using System.Text;
using HaulCue.Telemetry.Protocol;

namespace HaulCue.Protocol.Tests;

public enum FixtureReadError
{
    FrameTooShort,
    InvalidMagic,
    UnsupportedMajor,
    Updating,
    SequenceChanged,
    UnsafeLayout,
    EventGap,
}

public sealed record ProtocolFixture(
    string Name,
    byte[] Bytes,
    FixtureReadError? ExpectedResult,
    ulong SequenceAfterCopy);

public sealed class ProtocolFixtureSuite : IReadOnlyCollection<ProtocolFixture>
{
    private readonly Dictionary<string, ProtocolFixture> fixtures;

    private ProtocolFixtureSuite(
        (int Major, int Minor) protocolVersion,
        Dictionary<string, ProtocolFixture> fixtures)
    {
        ProtocolVersion = protocolVersion;
        this.fixtures = fixtures;
    }

    public (int Major, int Minor) ProtocolVersion { get; }

    public int Count => fixtures.Count;

    public ProtocolFixture this[string name] => fixtures[name];

    public static ProtocolFixtureSuite Load()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "fixtures", "protocol");
        var lines = File.ReadAllLines(Path.Combine(root, "manifest.txt"));
        Assert.Contains("fixture_schema=1", lines);
        Assert.Contains("digest=sha256", lines);
        int major = ParseSetting(lines, "protocol_major");
        int minor = ParseSetting(lines, "protocol_minor");
        var fixtures = new Dictionary<string, ProtocolFixture>(StringComparer.Ordinal);

        foreach (string line in lines.Where(line => line.Length > 0 && char.IsLetter(line[0]) && line.Contains('|')).Skip(1))
        {
            string[] columns = line.Split('|');
            Assert.Equal(5, columns.Length);
            byte[] bytes = File.ReadAllBytes(Path.Combine(root, columns[1]));
            string actualDigest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            Assert.Equal(columns[4], actualDigest);
            FixtureReadError? expected = columns[2] == "Ok"
                ? null
                : Enum.Parse<FixtureReadError>(columns[2]);
            fixtures.Add(columns[0], new ProtocolFixture(
                columns[0],
                bytes,
                expected,
                ulong.Parse(columns[3], System.Globalization.CultureInfo.InvariantCulture)));
        }

        return new ProtocolFixtureSuite((major, minor), fixtures);
    }

    public IEnumerator<ProtocolFixture> GetEnumerator() => fixtures.Values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static int ParseSetting(string[] lines, string name)
    {
        string prefix = name + "=";
        string value = Assert.Single(lines, line => line.StartsWith(prefix, StringComparison.Ordinal));
        return int.Parse(value[prefix.Length..], System.Globalization.CultureInfo.InvariantCulture);
    }
}

public sealed record FixtureReadResult(
    FixtureReadError? Error,
    double? SpeedMetresPerSecond = null,
    string? CargoName = null,
    string? DestinationCity = null,
    string? TrailerId = null,
    bool DestinationCityTruncated = false,
    IReadOnlyList<ulong>? EventIds = null,
    (double X, double Y, double Z)? WorldPosition = null,
    (float Heading, float Pitch, float Roll)? WorldOrientation = null,
    int? RestStopMinutes = null);

public static class ProtocolFixtureCodec
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly byte[] Magic = "HAULCUE\0"u8.ToArray();

    public static FixtureReadResult Read(ReadOnlySpan<byte> frame, ulong sequenceAfterCopy)
    {
        if (frame.Length < TelemetryProtocolV1.MinimumIdentityPrefixSize)
        {
            return new(FixtureReadError.FrameTooShort);
        }

        if (!frame[..Magic.Length].SequenceEqual(Magic))
        {
            return new(FixtureReadError.InvalidMagic);
        }

        ushort major = ReadU16(frame, TelemetryProtocolV1.HeaderMajorOffset);
        ushort minor = ReadU16(frame, TelemetryProtocolV1.HeaderMinorOffset);
        if (major != TelemetryProtocolV1.MajorVersion)
        {
            return new(FixtureReadError.UnsupportedMajor);
        }

        if (frame.Length < TelemetryProtocolV1.HeaderSequenceOffset + sizeof(ulong))
        {
            return new(FixtureReadError.FrameTooShort);
        }

        ulong sequence = ReadU64(frame, TelemetryProtocolV1.HeaderSequenceOffset);
        if ((sequence & 1) != 0)
        {
            return new(FixtureReadError.Updating);
        }

        if (sequence != sequenceAfterCopy)
        {
            return new(FixtureReadError.SequenceChanged);
        }

        if (!HasSafeLayout(frame, minor))
        {
            return new(FixtureReadError.UnsafeLayout);
        }

        ulong oldest = ReadU64(frame, TelemetryProtocolV1.HeaderOldestEventIdOffset);
        ulong newest = ReadU64(frame, TelemetryProtocolV1.HeaderNewestEventIdOffset);
        int snapshotOffset = checked((int)ReadU32(frame, TelemetryProtocolV1.HeaderSnapshotOffsetOffset));
        int eventRingOffset = checked((int)ReadU32(frame, TelemetryProtocolV1.HeaderEventRingOffsetOffset));
        int eventRecordSize = checked((int)ReadU32(frame, TelemetryProtocolV1.HeaderEventRecordSizeOffset));
        uint eventCapacity = ReadU32(frame, TelemetryProtocolV1.HeaderEventCapacityOffset);
        uint snapshotStructureSize = ReadU32(frame, snapshotOffset + TelemetryProtocolV1.SnapshotStructureSizeOffset);
        uint announcedSnapshotSize = ReadU32(frame, TelemetryProtocolV1.HeaderSnapshotSizeOffset);
        if ((minor <= TelemetryProtocolV1.MinorVersion && snapshotStructureSize != TelemetryProtocolV1.SnapshotSize)
            || snapshotStructureSize < TelemetryProtocolV1.SnapshotSize
            || snapshotStructureSize > announcedSnapshotSize)
        {
            return new(FixtureReadError.UnsafeLayout);
        }
        uint trailerCount = ReadU32(frame, snapshotOffset + TelemetryProtocolV1.SnapshotTrailerCountOffset);
        if (trailerCount > TelemetryProtocolV1.TrailerCapacity)
        {
            return new(FixtureReadError.UnsafeLayout);
        }
        if (trailerCount > 0)
        {
            int firstTrailer = snapshotOffset + TelemetryProtocolV1.SnapshotTrailerArrayOffset;
            if (ReadU32(frame, firstTrailer + TelemetryProtocolV1.TrailerStructureSizeOffset) != TelemetryProtocolV1.TrailerRecordSize)
            {
                return new(FixtureReadError.UnsafeLayout);
            }
        }
        var eventIds = new List<ulong>();
        if (newest != 0)
        {
            if (oldest == 0 || newest < oldest || newest - oldest >= eventCapacity)
            {
                return new(FixtureReadError.EventGap);
            }

            for (ulong expected = oldest; ; expected++)
            {
                ulong slot = (expected - 1) % eventCapacity;
                int offset = checked(eventRingOffset + ((int)slot * eventRecordSize));
                uint eventStructureSize = ReadU32(frame, offset + TelemetryProtocolV1.EventStructureSizeOffset);
                if ((minor <= TelemetryProtocolV1.MinorVersion && eventStructureSize != TelemetryProtocolV1.EventRecordSize)
                    || eventStructureSize < TelemetryProtocolV1.EventRecordSize
                    || eventStructureSize > eventRecordSize)
                {
                    return new(FixtureReadError.UnsafeLayout);
                }
                if (ReadU64(frame, offset + TelemetryProtocolV1.EventIdOffset) != expected)
                {
                    return new(FixtureReadError.EventGap);
                }

                eventIds.Add(expected);
                if (expected == newest)
                {
                    break;
                }
            }
        }

        ulong validity = ReadU64(frame, TelemetryProtocolV1.HeaderSnapshotValidityLowOffset);
        string? cargoName = (validity & (1UL << 19)) != 0
            ? ReadUtf8(frame, snapshotOffset + TelemetryProtocolV1.SnapshotCargoNameOffset).Text
            : null;
        var destination = (validity & (1UL << 16)) != 0
            ? ReadUtf8(frame, snapshotOffset + TelemetryProtocolV1.SnapshotDestinationCityOffset)
            : (null, false);
        double? speed = (validity & (1UL << 2)) != 0
            ? ReadF64(frame, snapshotOffset + TelemetryProtocolV1.SnapshotDrivingOffset + TelemetryProtocolV1.DrivingSpeedOffset)
            : null;
        string? trailerId = null;
        if ((validity & (1UL << 30)) != 0 && trailerCount > 0)
        {
            int trailerOffset = snapshotOffset + TelemetryProtocolV1.SnapshotTrailerArrayOffset;
            ulong trailerValidity = ReadU64(frame, trailerOffset + TelemetryProtocolV1.TrailerValidityOffset);
            if ((trailerValidity & ((1UL << 0) | (1UL << 6))) == ((1UL << 0) | (1UL << 6)))
            {
                trailerId = ReadUtf8(frame, trailerOffset + TelemetryProtocolV1.TrailerIdOffset, TelemetryProtocolV1.Utf8ShortCapacity).Text;
            }
        }
        // Bits 31 and 32 were reserved in 1.0, so a minor 0 frame never carries them.
        int world = snapshotOffset + TelemetryProtocolV1.SnapshotWorldOffset;
        (double, double, double)? worldPosition = null;
        (float, float, float)? worldOrientation = null;
        if (minor >= 1 && (validity & (1UL << 31)) != 0)
        {
            worldPosition = (
                ReadF64(frame, world + TelemetryProtocolV1.WorldPositionXOffset),
                ReadF64(frame, world + TelemetryProtocolV1.WorldPositionYOffset),
                ReadF64(frame, world + TelemetryProtocolV1.WorldPositionZOffset));
            worldOrientation = (
                ReadF32(frame, world + TelemetryProtocolV1.WorldHeadingOffset),
                ReadF32(frame, world + TelemetryProtocolV1.WorldPitchOffset),
                ReadF32(frame, world + TelemetryProtocolV1.WorldRollOffset));
        }
        int? restStopMinutes = minor >= 1 && (validity & (1UL << 32)) != 0
            ? BinaryPrimitives.ReadInt32LittleEndian(frame[(world + TelemetryProtocolV1.WorldRestStopMinutesOffset)..])
            : null;
        return new(
            null,
            speed,
            cargoName,
            destination.Text,
            trailerId,
            destination.Truncated,
            eventIds,
            worldPosition,
            worldOrientation,
            restStopMinutes);
    }

    public static byte[] WriteHappyPath()
    {
        var frame = new byte[TelemetryProtocolV1.FrameSize];
        Magic.CopyTo(frame, 0);
        WriteU16(frame, 8, 1); WriteU16(frame, 10, 1);
        WriteU32(frame, 12, 256); WriteU32(frame, 16, 24_832);
        WriteU32(frame, 20, 256); WriteU32(frame, 24, 8_192);
        WriteU32(frame, 28, 8_448); WriteU32(frame, 32, 256); WriteU32(frame, 36, 64);
        WriteU64(frame, 40, 42); WriteU64(frame, 48, 0x1122_3344_5566_7788);
        WriteU64(frame, 56, 5_000_000_000); WriteU64(frame, 64, 66); WriteU64(frame, 72, 3);
        WriteU64(frame, 80, 66); WriteU64(frame, 88, 2); WriteU64(frame, 128, 3);
        WriteU64(frame, 136, (1UL << 0) | (1UL << 2) | (1UL << 16) | (1UL << 19) | (1UL << 30) | (1UL << 31) | (1UL << 32));

        int snapshot = TelemetryProtocolV1.SnapshotOffset;
        WriteU32(frame, snapshot, 8_192); WriteU16(frame, snapshot + 4, 1);
        WriteU16(frame, snapshot + 6, 1); WriteU16(frame, snapshot + 8, 0);
        WriteU32(frame, snapshot + 12, 1); WriteU64(frame, snapshot + 16, 12_345);
        WriteU64(frame, snapshot + 48, (1UL << 1) | (1UL << 20));
        WriteU64(frame, snapshot + 64, 0x8877_6655_4433_2211);
        WriteF64(frame, snapshot + 128, 22.5);
        WriteUtf8(frame, snapshot + 1296, 128, "München → Köln", false);
        WriteUtf8(frame, snapshot + 1692, 128, new string('Z', 127) + "ä", false);

        int world = snapshot + 7_168;
        WriteF64(frame, world, -12_345.5); WriteF64(frame, world + 8, 87.25); WriteF64(frame, world + 16, 6_789.125);
        WriteF32(frame, world + 24, 0.25f); WriteF32(frame, world + 28, -0.03125f); WriteF32(frame, world + 32, 0.015625f);
        WriteI32(frame, world + 36, 437);

        int trailer = snapshot + 2048;
        WriteU32(frame, trailer, 512); WriteU32(frame, trailer + 4, 0);
        WriteU64(frame, trailer + 8, 67); WriteU64(frame, trailer + 16, 1);
        WriteUtf8(frame, trailer + 96, 64, "trailer-ä", false);

        for (ulong eventId = 3; eventId <= 66; eventId++)
        {
            int slot = (int)((eventId - 1) % 64);
            int eventOffset = 8_448 + (slot * 256);
            WriteU32(frame, eventOffset, 256);
            WriteU16(frame, eventOffset + 4, eventId == 65 ? (ushort)2 : eventId == 66 ? (ushort)5 : (ushort)1);
            WriteU64(frame, eventOffset + 8, eventId);
            WriteU64(frame, eventOffset + 16, eventId * 1_000_000);
            WriteI64(frame, eventOffset + 24, 12_000 + (long)eventId);
            WriteI32(frame, eventOffset + 72, eventId == 66 ? 0 : -1);
            if (eventId == 65) WriteUtf8(frame, eventOffset + 80, 128, "München → Köln", false);
            if (eventId == 66) WriteUtf8(frame, eventOffset + 80, 128, "trailer-ä", false);
        }

        return frame;
    }

    private static bool HasSafeLayout(ReadOnlySpan<byte> frame, ushort minor)
    {
        uint headerSize = ReadU32(frame, 12); uint frameSize = ReadU32(frame, 16);
        uint snapshotOffset = ReadU32(frame, 20); uint snapshotSize = ReadU32(frame, 24);
        uint eventOffset = ReadU32(frame, 28); uint eventSize = ReadU32(frame, 32); uint capacity = ReadU32(frame, 36);
        if (frameSize > frame.Length || headerSize > frameSize || snapshotOffset < headerSize || eventOffset < snapshotOffset)
        {
            return false;
        }

        ulong snapshotEnd = (ulong)snapshotOffset + snapshotSize;
        ulong eventEnd = (ulong)eventOffset + ((ulong)eventSize * capacity);
        bool safeMinimums = headerSize >= 256 && snapshotSize >= 8_192 && eventSize >= 256 && capacity >= 64
            && snapshotEnd <= eventOffset && eventEnd <= frameSize;
        if (!safeMinimums) return false;
        return minor > TelemetryProtocolV1.MinorVersion || (headerSize == 256 && frameSize == 24_832 && snapshotOffset == 256
            && snapshotSize == 8_192 && eventOffset == 8_448 && eventSize == 256 && capacity == 64);
    }

    private static (string? Text, bool Truncated) ReadUtf8(ReadOnlySpan<byte> frame, int offset, int capacity = TelemetryProtocolV1.Utf8LongCapacity)
    {
        ushort length = ReadU16(frame, offset); ushort flags = ReadU16(frame, offset + 2);
        if ((flags & ~3) != 0 || (flags & 1) == 0 || length > capacity || ((flags & 2) != 0 && (flags & 1) == 0))
            return (null, false);
        try { return (StrictUtf8.GetString(frame.Slice(offset + 4, length)), (flags & 2) != 0); }
        catch (DecoderFallbackException) { return (null, false); }
    }

    private static ushort ReadU16(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b[o..]);
    private static uint ReadU32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b[o..]);
    private static ulong ReadU64(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt64LittleEndian(b[o..]);
    private static double ReadF64(ReadOnlySpan<byte> b, int o) => BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(b[o..]));
    private static float ReadF32(ReadOnlySpan<byte> b, int o) => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(b[o..]));
    private static void WriteF32(Span<byte> b, int o, float v) => BinaryPrimitives.WriteInt32LittleEndian(b[o..], BitConverter.SingleToInt32Bits(v));
    private static void WriteU16(Span<byte> b, int o, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(b[o..], v);
    private static void WriteU32(Span<byte> b, int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b[o..], v);
    private static void WriteI32(Span<byte> b, int o, int v) => BinaryPrimitives.WriteInt32LittleEndian(b[o..], v);
    private static void WriteU64(Span<byte> b, int o, ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(b[o..], v);
    private static void WriteI64(Span<byte> b, int o, long v) => BinaryPrimitives.WriteInt64LittleEndian(b[o..], v);
    private static void WriteF64(Span<byte> b, int o, double v) => BinaryPrimitives.WriteInt64LittleEndian(b[o..], BitConverter.DoubleToInt64Bits(v));
    private static void WriteUtf8(Span<byte> b, int o, int capacity, string text, bool truncated)
    {
        byte[] encoded = StrictUtf8.GetBytes(text);
        if (encoded.Length > capacity)
        {
            int prefixLength = capacity;
            while (prefixLength > 0 && (encoded[prefixLength] & 0xC0) == 0x80)
            {
                prefixLength--;
            }
            encoded = encoded[..prefixLength];
            truncated = true;
        }
        WriteU16(b, o, (ushort)encoded.Length); WriteU16(b, o + 2, truncated ? (ushort)3 : (ushort)1);
        encoded.CopyTo(b[(o + 4)..]);
    }
}
