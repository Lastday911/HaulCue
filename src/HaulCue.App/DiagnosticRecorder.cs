using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App;

internal sealed record DiagnosticRecord(int Schema, long Sequence, long ElapsedTicks,
    TelemetryUpdate? Update = null, string? EndReason = null, bool OutputAllowed = true, RuleReplayState? RuleState = null);

// The telemetry reader only offers immutable updates to a bounded queue. All
// serialization and disk work happen on the recording worker, never in callbacks.
internal sealed class DiagnosticRecorder(string directory, bool includeNames = false,
    TimeProvider? clock = null, long maximumBytes = 250_000_000, Func<string, Stream>? openFile = null,
    bool includePosition = false) : IDisposable
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly object gate = new();
    private Session? session;
    private bool disposed;
    public bool IsRecording { get { lock (gate) return session?.Accepting == true; } }
    public string? LastStopReason { get { lock (gate) return session?.Reason; } }

    public bool Start()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentOutOfRangeException.ThrowIfLessThan(maximumBytes, 2048);
            if (session is { Worker.IsCompleted: false }) return false;
            session = new Session(time.GetTimestamp());
            var started = session;
            started.Timer = time.CreateTimer(_ => Stop(started, "duration"), null, TimeSpan.FromHours(2), Timeout.InfiniteTimeSpan);
            started.Worker = Task.Run(() => WriteAsync(started));
            return true;
        }
    }

    public void Observe(TelemetryUpdate update, bool outputAllowed = true, Func<RuleReplayState>? captureRuleState = null)
    {
        lock (gate)
        {
            if (session is not { Accepting: true } active) return;
            var elapsed = time.GetElapsedTime(active.Started);
            if (elapsed >= TimeSpan.FromHours(2)) { Stop(active, "duration"); return; }
            var state = active.First ? captureRuleState?.Invoke() ?? new RuleReplayState(true, []) : null;
            active.First = false;
            if (!active.Updates.Writer.TryWrite((elapsed.Ticks, update, outputAllowed, state)))
                Stop(active, "overflow");
        }
    }

    public Task StopAsync(string reason = "manual")
    {
        lock (gate)
        {
            if (session is null) return Task.CompletedTask;
            Stop(session, reason);
            return DrainAsync(session);
        }
    }

    private async Task DrainAsync(Session active)
    {
        if (active.Reason == "write-timeout") return;
        try { await active.Worker.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
        catch (TimeoutException)
        {
            lock (gate) active.Reason = "write-timeout";
            // A broken driver may ignore cancellation. The background worker owns
            // its stream until it returns, but must not hold the app lifetime open.
            try { active.Cancel.Cancel(); } catch (ObjectDisposedException) { }
        }
    }

    private void Stop(Session active, string reason)
    {
        lock (gate)
        {
            if (!active.Accepting) return;
            active.Accepting = false;
            active.Reason = reason;
            active.Updates.Writer.TryComplete();
        }
    }

    private async Task WriteAsync(Session active)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"recording-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.haulcue.jsonl");
            await using var stream = openFile?.Invoke(path) ?? new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, true);
            var key = RandomNumberGenerator.GetBytes(32);
            long sequence = 0;
            long elapsed = 0;
            await Write(new(1, sequence, 0));
            await foreach (var entry in active.Updates.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                active.Cancel.Token.ThrowIfCancellationRequested();
                elapsed = entry.Ticks;
                var update = includeNames ? entry.Update : Redact(entry.Update, key);
                // Where the truck drove is personal even without any name, so the
                // position needs its own explicit option.
                if (!includePosition && update.Snapshot.World is not null)
                    update = update with { Snapshot = update.Snapshot with { World = null } };
                // Preserve the real update and all its events. The first entry's
                // name-free checkpoint reconstructs the pre-update hysteresis state.
                var bytes = Encode(new(1, sequence + 1, elapsed, update, OutputAllowed: entry.OutputAllowed, RuleState: entry.RuleState));
                // Reserve room for a terminal record; never cut a JSON line in half.
                if (bytes.Length > 1_000_000 || stream.Position + bytes.Length + 1024 > maximumBytes)
                {
                    Stop(active, "size");
                    lock (gate) active.Reason = "size";
                    break;
                }
                sequence++;
                await stream.WriteAsync(bytes, active.Cancel.Token).ConfigureAwait(false);
            }
            var endTime = Math.Min(TimeSpan.FromHours(2).Ticks, time.GetElapsedTime(active.Started).Ticks);
            await Write(new(1, ++sequence, Math.Max(elapsed, endTime), EndReason: active.Reason));
            await stream.FlushAsync(active.Cancel.Token).ConfigureAwait(false);

            async Task Write(DiagnosticRecord value)
            {
                var bytes = Encode(value);
                active.Cancel.Token.ThrowIfCancellationRequested();
                await stream.WriteAsync(bytes, active.Cancel.Token).ConfigureAwait(false);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            lock (gate) { Stop(active, "write-error"); active.Reason = "write-error"; }
        }
        catch (OperationCanceledException) when (active.Cancel.IsCancellationRequested) { }
        finally { active.Timer?.Dispose(); active.Cancel.Dispose(); }
    }

    private static byte[] Encode(DiagnosticRecord value) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + "\n");

    private static TelemetryUpdate Redact(TelemetryUpdate update, byte[] key)
    {
        TelemetryText? Text(TelemetryText? text) => text is null ? null : text with
        { Value = "anon-" + Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(text.Value))) };
        var s = update.Snapshot;
        return update with
        {
            Snapshot = s with
            {
                Job = s.Job is not { } j ? null : j with
                {
                    CargoName = Text(j.CargoName),
                    SourceCity = Text(j.SourceCity),
                    SourceCompany = Text(j.SourceCompany),
                    DestinationCity = Text(j.DestinationCity),
                    DestinationCompany = Text(j.DestinationCompany)
                },
                TruckIdentity = s.TruckIdentity is not { } t ? null : t with { Id = Text(t.Id), Make = Text(t.Make), Model = Text(t.Model), LicensePlate = Text(t.LicensePlate) },
                Trailers = s.Trailers?.Select(t => t with
                {
                    Id = Text(t.Id),
                    Brand = Text(t.Brand),
                    Model = Text(t.Model),
                    LicensePlate = Text(t.LicensePlate),
                    LicenseCountry = Text(t.LicenseCountry),
                    CargoAccessoryId = Text(t.CargoAccessoryId)
                }).ToArray(),
            },
            Events = update.Events.Select(e => e with { Text = Text(e.Text) }).ToArray(),
        };
    }

    public void Dispose()
    {
        lock (gate) disposed = true;
        StopAsync("shutdown").GetAwaiter().GetResult();
    }

    private sealed class Session(long started)
    {
        public long Started { get; } = started;
        public ITimer? Timer { get; set; }
        public CancellationTokenSource Cancel { get; } = new();
        public bool First { get; set; } = true;
        public Channel<(long Ticks, TelemetryUpdate Update, bool OutputAllowed, RuleReplayState? RuleState)> Updates { get; } = Channel.CreateBounded<(long, TelemetryUpdate, bool, RuleReplayState?)>(
            new BoundedChannelOptions(256) { SingleReader = true, SingleWriter = false, AllowSynchronousContinuations = false });
        public bool Accepting { get; set; } = true;
        public string? Reason { get; set; }
        public Task Worker { get; set; } = Task.CompletedTask;
    }
}

internal static class DiagnosticReplay
{
    // Reading a recording has no live NVDA, keyboard, process or telemetry effects.
    public static IReadOnlyList<DiagnosticRecord> Read(string path)
    {
        if (new FileInfo(path).Length > 250_000_000) throw new InvalidDataException("Replay exceeds the recording size limit.");
        List<DiagnosticRecord> entries = [];
        long sequence = 0;
        long elapsed = 0;
        bool ended = false;
        foreach (var line in File.ReadLines(path, new UTF8Encoding(false, true)))
        {
            if (Encoding.UTF8.GetByteCount(line) > 1_000_000) throw new InvalidDataException("Oversized replay record.");
            var entry = JsonSerializer.Deserialize<DiagnosticRecord>(line) ?? throw new InvalidDataException("Empty replay record.");
            if (ended || entry.Schema != 1 || entry.Sequence != sequence++ || entry.ElapsedTicks < elapsed || entry.ElapsedTicks > TimeSpan.FromHours(2).Ticks)
                throw new InvalidDataException("Incompatible, reordered or damaged replay.");
            elapsed = entry.ElapsedTicks;
            if (entry.Sequence == 0)
            {
                if (entry.Update is not null || entry.EndReason is not null) throw new InvalidDataException("Missing replay header.");
                continue;
            }
            if (entry.EndReason is not null)
            {
                if (entry.Update is not null || entry.EndReason is not ("manual" or "shutdown" or "duration" or "size")) throw new InvalidDataException("Incomplete replay.");
                ended = true;
            }
            else if (entry.Update is { Snapshot: not null, Events: not null } update && Enum.IsDefined(update.Kind) && Enum.IsDefined(update.Snapshot.Status))
            {
                if (entries.Count == 0 && entry.RuleState is null) throw new InvalidDataException("Missing replay checkpoint.");
                entries.Add(entry);
            }
            else throw new InvalidDataException("Missing replay update.");
        }
        if (!ended) throw new InvalidDataException("Replay was not closed cleanly.");
        return entries;
    }
}
