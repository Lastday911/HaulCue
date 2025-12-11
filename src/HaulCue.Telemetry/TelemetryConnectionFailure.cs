using HaulCue.Telemetry.Protocol;

namespace HaulCue.Telemetry;

public readonly record struct TelemetryProtocolVersion(ushort Major, ushort Minor)
{
    public static TelemetryProtocolVersion Supported { get; } = new(
        TelemetryProtocolV1.MajorVersion,
        TelemetryProtocolV1.MinorVersion);

    public override string ToString() => $"{Major}.{Minor}";
}

public enum TelemetryConnectionFailureKind
{
    MissingPlugin,
    IncompatibleProtocol,
    UnsupportedEnvironment,
    BackendAccess,
    ProcessDetection,
    WriterFailure,
}

public sealed record TelemetryConnectionFailure(
    TelemetryConnectionFailureKind Kind,
    TelemetryProtocolVersion Expected,
    TelemetryProtocolVersion? Found,
    int? ErrorCode = null)
{
    public static TelemetryConnectionFailure Backend(
        TelemetryConnectionFailureKind kind = TelemetryConnectionFailureKind.BackendAccess,
        int? errorCode = null) => new(kind, TelemetryProtocolVersion.Supported, null, errorCode);
}
