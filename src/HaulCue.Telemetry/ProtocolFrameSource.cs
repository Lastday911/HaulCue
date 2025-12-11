using System.IO.MemoryMappedFiles;
using HaulCue.Telemetry.Protocol;

namespace HaulCue.Telemetry;

public enum ProtocolFrameSourceResult
{
    Success,
    Unavailable,
    Updating,
    IncompatibleSize,
    Failed,
}

public interface IProtocolFrameSource : IDisposable
{
    ProtocolFrameSourceResult TryCopyFrame(byte[] destination);
}

public interface IResettableProtocolFrameSource
{
    void Reset();
}

public interface IProtocolFrameSourceDiagnostics
{
    TelemetryProtocolVersion? FoundVersion { get; }
    int? ErrorCode => null;
}

public sealed class SharedMemoryProtocolFrameSource :
    IProtocolFrameSource,
    IResettableProtocolFrameSource,
    IProtocolFrameSourceDiagnostics
{
    private readonly string mappingName;
    private readonly object sync = new();
    private MemoryMappedFile? mapping;
    private MemoryMappedViewAccessor? view;
    private TelemetryProtocolVersion? foundVersion;
    private bool disposed;
    public int? ErrorCode { get; private set; }

    public SharedMemoryProtocolFrameSource(string mappingName = TelemetryProtocolV1.MappingName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mappingName);
        this.mappingName = mappingName;
    }

    public TelemetryProtocolVersion? FoundVersion
    {
        get
        {
            lock (sync)
            {
                return foundVersion;
            }
        }
    }

    public ProtocolFrameSourceResult TryCopyFrame(byte[] destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (destination.Length < TelemetryProtocolV1.FrameSize)
        {
            throw new ArgumentException("The frame destination is too small.", nameof(destination));
        }

        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ErrorCode = null;
            var openResult = EnsureOpen();
            if (openResult != ProtocolFrameSourceResult.Success)
            {
                return openResult;
            }

            try
            {
                var before = unchecked((ulong)view!.ReadInt64(TelemetryProtocolV1.SequenceOffset));
                Thread.MemoryBarrier();
                if ((before & 1) != 0)
                {
                    return ProtocolFrameSourceResult.Updating;
                }

                var announcedFrameSize = view.ReadUInt32(TelemetryProtocolV1.HeaderFrameSizeOffset);
                var announcedCopyLength = Math.Max(
                    (long)announcedFrameSize,
                    TelemetryProtocolV1.FrameSize);
                if (announcedCopyLength > destination.Length
                    || announcedCopyLength > view.Capacity
                    || announcedCopyLength > TelemetryProtocolV1.MaximumCompatibleFrameSize)
                {
                    return ProtocolFrameSourceResult.IncompatibleSize;
                }

                var copyLength = checked((int)announcedCopyLength);
                var copied = view.ReadArray(0, destination, 0, copyLength);
                Thread.MemoryBarrier();
                var after = unchecked((ulong)view.ReadInt64(TelemetryProtocolV1.SequenceOffset));
                return copied == copyLength && before == after && (after & 1) == 0
                    ? ProtocolFrameSourceResult.Success
                    : ProtocolFrameSourceResult.Updating;
            }
            catch (IOException error)
            {
                CloseMapping();
                ErrorCode = error.HResult;
                return ProtocolFrameSourceResult.Unavailable;
            }
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            CloseMapping();
        }
    }

    public void Reset()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            CloseMapping();
        }
    }

    private ProtocolFrameSourceResult EnsureOpen()
    {
        if (view is not null)
        {
            return view.Capacity < TelemetryProtocolV1.FrameSize
                ? ProtocolFrameSourceResult.IncompatibleSize
                : ProtocolFrameSourceResult.Success;
        }

        try
        {
            mapping = MemoryMappedFile.OpenExisting(mappingName, MemoryMappedFileRights.Read);
            view = mapping.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            foundVersion = ReadIdentityVersion(view);
            if (view.Capacity < TelemetryProtocolV1.FrameSize)
            {
                return ProtocolFrameSourceResult.IncompatibleSize;
            }

            return ProtocolFrameSourceResult.Success;
        }
        catch (FileNotFoundException)
        {
            CloseMapping();
            return ProtocolFrameSourceResult.Unavailable;
        }
        catch (UnauthorizedAccessException error)
        {
            CloseMapping();
            ErrorCode = error.HResult;
            return ProtocolFrameSourceResult.Failed;
        }
        catch (IOException error)
        {
            CloseMapping();
            ErrorCode = error.HResult;
            return ProtocolFrameSourceResult.Failed;
        }
    }

    private void CloseMapping()
    {
        view?.Dispose();
        view = null;
        mapping?.Dispose();
        mapping = null;
        foundVersion = null;
    }

    private static TelemetryProtocolVersion? ReadIdentityVersion(
        MemoryMappedViewAccessor accessor)
    {
        if (accessor.Capacity < TelemetryProtocolV1.MinimumIdentityPrefixSize
            || unchecked((ulong)accessor.ReadInt64(TelemetryProtocolV1.HeaderMagicOffset))
                != TelemetryProtocolV1.MagicLittleEndian)
        {
            return null;
        }

        return new TelemetryProtocolVersion(
            accessor.ReadUInt16(TelemetryProtocolV1.HeaderMajorOffset),
            accessor.ReadUInt16(TelemetryProtocolV1.HeaderMinorOffset));
    }
}
