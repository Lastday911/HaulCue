using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App;

// Logs store the numeric value, so new events are only ever appended.
internal enum TechnicalEvent { Started, Stopped, Connection, PluginFailure, ApplicationFailure, RecordingStarted, RecordingStopped, TelemetryBaseline, SpeechUnavailable, SpeechRestored }

internal sealed class TechnicalLog : IDisposable
{
    private readonly Channel<Entry> queue = Channel.CreateBounded<Entry>(new BoundedChannelOptions(256)
    { SingleReader = true, SingleWriter = false, AllowSynchronousContinuations = false });
    private readonly Task worker;
    private readonly CancellationTokenSource cancellation = new();
    private long dropped;
    private int failed;
    public bool HasFailed => Volatile.Read(ref failed) != 0;

    public TechnicalLog(string directory, long maximumBytes = 1_000_000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumBytes, 256);
        worker = Task.Run(async () =>
        {
            try
            {
                Directory.CreateDirectory(directory);
                await foreach (var entry in queue.Reader.ReadAllAsync().ConfigureAwait(false))
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry with { Dropped = Interlocked.Exchange(ref dropped, 0) }) + "\n");
                    // Reuse the old log family so upgrades do not create a second
                    // five-file budget alongside the previous plugin-only logs.
                    string PathAt(int i) => Path.Combine(directory, i == 0 ? "plugin-failures.jsonl" : $"plugin-failures.{i}.jsonl");
                    if (File.Exists(PathAt(0)) && new FileInfo(PathAt(0)).Length + bytes.Length > maximumBytes)
                        for (var i = 4; i >= 1; i--)
                            if (File.Exists(PathAt(i - 1))) File.Move(PathAt(i - 1), PathAt(i), true);
                    await using var stream = new FileStream(PathAt(0), FileMode.Append, FileAccess.Write, FileShare.Read, 4096, true);
                    await stream.WriteAsync(bytes, cancellation.Token).ConfigureAwait(false);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Volatile.Write(ref failed, 1);
                queue.Writer.TryComplete();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        });
    }

    // No free-form exception strings, paths, names, key strokes or snapshots can
    // enter the normal log through this interface.
    public void Write(TechnicalEvent kind, TelemetryStatus? status = null, int? errorCode = null)
    {
        Enqueue(new(DateTimeOffset.UtcNow, kind, status, errorCode,
            Build: kind == TechnicalEvent.Started ? BuildIdentity.Version : null));
    }

    public void WriteFailure(PluginFailureRecord record) => Enqueue(new(
        record.OccurredAtUtc, TechnicalEvent.PluginFailure, null, record.Failure.ErrorCode,
        FailureKind: record.Failure.Kind, Build: BuildIdentity.Version));

    public void Observe(TelemetryUpdate update)
    {
        if (update.Kind == TelemetryUpdateKind.Baseline)
            Enqueue(new(DateTimeOffset.UtcNow, TechnicalEvent.TelemetryBaseline,
                update.Snapshot.Status, null, Baseline: update.BaselineReason,
                Revision: update.Snapshot.Revision));
    }

    private void Enqueue(Entry entry)
    {
        if (!queue.Writer.TryWrite(entry)) Interlocked.Increment(ref dropped);
    }

    public void Dispose()
    {
        queue.Writer.TryComplete();
        try { worker.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(); }
        catch (TimeoutException) { Volatile.Write(ref failed, 1); cancellation.Cancel(); }
        if (worker.IsCompleted) cancellation.Dispose();
    }
    private sealed record Entry(DateTimeOffset Utc, TechnicalEvent Event, TelemetryStatus? Status, int? ErrorCode,
        long Dropped = 0, string? Build = null, TelemetryConnectionFailureKind? FailureKind = null,
        TelemetryBaselineReason? Baseline = null, long? Revision = null);
}
