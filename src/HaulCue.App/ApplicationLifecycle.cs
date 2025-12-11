using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App;

public interface IOutputGuard
{
    bool IsOutputAllowed { get; }
}

public interface IContinuouslyMonitoredOutputGuard : IOutputGuard
{
    // Every denied observation advances this counter; later allowed reads do not clear it.
    long SuppressionGeneration { get; }
}

public sealed class ApplicationLifecycle
{
    private readonly ITelemetryFeed _telemetry;
    private readonly IAnnouncementOutput _output;
    private readonly OutputLanguage _language;
    private readonly UnitSystem _units;
    private readonly IOutputGuard _outputGuard;
    private readonly TelemetryRuleEngine _ruleEngine;
    private readonly ConnectionAnnouncements? _connectionAnnouncements;
    private readonly Action<TelemetryUpdate, bool, Func<RuleReplayState>>? _observeDiagnostic;
    private readonly IServiceMapSource? _serviceMap;
    private readonly Func<string, bool>? _copyText;
    private readonly object _dispatchGate = new();
    private ulong _manualGeneration;
    private CancellationTokenSource? _queryEpoch;

    public ApplicationLifecycle(
        ITelemetryFeed telemetry,
        IAnnouncementOutput output,
        EffectiveSettings settings,
        IOutputGuard? outputGuard = null,
        TelemetryRuleEngine? ruleEngine = null,
        ConnectionAnnouncements? connectionAnnouncements = null,
        Action<TelemetryUpdate, bool, Func<RuleReplayState>>? observeDiagnostic = null,
        IServiceMapSource? serviceMap = null,
        Func<string, bool>? copyText = null)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(settings);
        _telemetry = telemetry;
        _output = output;
        _language = OutputLanguageResolver.Resolve(settings.Language);
        _units = settings.Units;
        _outputGuard = outputGuard ?? AllowOutputGuard.Instance;
        // Production composes its enabled rules explicitly; tests may isolate the
        // lifecycle with an empty ruleset without touching live dependencies.
        _ruleEngine = ruleEngine ?? new TelemetryRuleEngine([]);
        _connectionAnnouncements = connectionAnnouncements;
        _observeDiagnostic = observeDiagnostic;
        _serviceMap = serviceMap;
        _copyText = copyText;
    }

    public async ValueTask RunAsync(
        IAsyncEnumerable<HotkeyCommand> commands,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commands);

        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_dispatchGate) _queryEpoch = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var commandTask = RunCommandsAsync(commands, lifetime.Token).AsTask();
        var rulesTask = RunRuleUpdatesAsync(lifetime.Token);
        try
        {
            var completed = await Task.WhenAny(commandTask, rulesTask).ConfigureAwait(false);
            await completed.ConfigureAwait(false);
            await commandTask.ConfigureAwait(false);
        }
        finally
        {
            lifetime.Cancel();
            try { await Task.WhenAll(commandTask, rulesTask).ConfigureAwait(false); }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            finally
            {
                lock (_dispatchGate) { _queryEpoch?.Dispose(); _queryEpoch = null; }
            }
        }
    }

    private async Task RunRuleUpdatesAsync(CancellationToken cancellationToken)
    {
        using var processing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var ruleEpoch = CancellationTokenSource.CreateLinkedTokenSource(processing.Token);
        var connectionEpoch = CancellationTokenSource.CreateLinkedTokenSource(processing.Token);
        var eventEpoch = CancellationTokenSource.CreateLinkedTokenSource(processing.Token);
        List<Task> inFlight = [];
        Task<bool>? moveNext = null;
        var monitoredGuard = _outputGuard as IContinuouslyMonitoredOutputGuard;
        var observedSuppression = monitoredGuard?.SuppressionGeneration ?? 0;
        TelemetryStatus? queryStatus = null;
        await using var reader = _telemetry.Updates.GetAsyncEnumerator(processing.Token);
        try
        {
            var startupGeneration = CaptureGeneration();
            SubmitConnection(_connectionAnnouncements?.Start(), connectionEpoch.Token, inFlight, startupGeneration);
            while (true)
            {
                moveNext ??= reader.MoveNextAsync().AsTask();
                using (var waiting = CancellationTokenSource.CreateLinkedTokenSource(processing.Token))
                {
                    var deadline = _connectionAnnouncements?.WaitForDeadlineAsync(waiting.Token);
                    try
                    {
                        await Task.WhenAny(deadline is null
                            ? [moveNext, .. inFlight] : [moveNext, deadline, .. inFlight]).ConfigureAwait(false);
                    }
                    finally { waiting.Cancel(); }
                }
                await ObserveCompletedAsync(inFlight).ConfigureAwait(false);
                var generation = CaptureGeneration();
                // Prefer a ready status update over an elapsed deadline so a recovered
                // connection cannot announce an already obsolete loss.
                if (!moveNext.IsCompleted)
                {
                    var message = _connectionAnnouncements?.Poll();
                    if (monitoredGuard is not null && monitoredGuard.SuppressionGeneration != observedSuppression)
                        RenewEpoch(ref connectionEpoch, processing.Token);
                    else SubmitConnection(message, connectionEpoch.Token, inFlight, generation);
                    continue;
                }
                if (!await moveNext.ConfigureAwait(false)) break;
                moveNext = null;
                var update = reader.Current;
                var outputAllowed = _outputGuard.IsOutputAllowed;
                var suppression = monitoredGuard?.SuppressionGeneration ?? 0;
                var desktopInterrupted = suppression != observedSuppression;
                observedSuppression = suppression;
                var connectionRevision = _connectionAnnouncements?.Revision;
                var connectionMessage = _connectionAnnouncements?.Observe(update.Snapshot.Status);
                if (desktopInterrupted || !outputAllowed || connectionRevision != _connectionAnnouncements?.Revision)
                    RenewEpoch(ref connectionEpoch, processing.Token);
                var isBaseline = desktopInterrupted || update.Kind == TelemetryUpdateKind.Baseline;
                _observeDiagnostic?.Invoke(desktopInterrupted ? update with
                {
                    Kind = TelemetryUpdateKind.Baseline,
                    BaselineReason = TelemetryBaselineReason.DataGap
                } : update, outputAllowed, () => _ruleEngine.CaptureReplayState(update.Snapshot));
                var eventsAvailable = update.Snapshot.Status is TelemetryStatus.Live or TelemetryStatus.Paused;
                if (isBaseline || !outputAllowed || !eventsAvailable)
                    RenewEpoch(ref eventEpoch, processing.Token);
                if (isBaseline || !outputAllowed || queryStatus != update.Snapshot.Status)
                {
                    lock (_dispatchGate)
                    {
                        if (_queryEpoch is not null) RenewEpoch(ref _queryEpoch, processing.Token);
                    }
                }
                queryStatus = update.Snapshot.Status;
                if (!outputAllowed || update.Snapshot.Status != TelemetryStatus.Live || isBaseline)
                {
                    // Cancel only unstarted automatic output from the old evidence epoch.
                    // Already handed-off speech retains the queue's ordinary stop contract.
                    RenewEpoch(ref ruleEpoch, processing.Token);
                }
                if (!outputAllowed)
                {
                    _ruleEngine.Reset();
                    continue;
                }
                if (!desktopInterrupted) SubmitConnection(connectionMessage, connectionEpoch.Token, inFlight, generation);

                // The feed owns event ordering, deduplication and gap/reconnect baselines.
                // Genuine delivery events may arrive while the game is paused in a menu.
                if (!isBaseline && eventsAvailable)
                {
                    foreach (var gameplayEvent in update.Events)
                        SubmitConnection(GameplayAnnouncement.Format(gameplayEvent, _language), eventEpoch.Token, inFlight, generation);
                }

                // Submit the entire batch before waiting for native speech. Stop must
                // see every older candidate, and the telemetry reader must keep draining.
                foreach (var message in _ruleEngine.Observe(update.Snapshot, isBaseline))
                {
                    lock (_dispatchGate)
                    {
                        // Stop/manual input can interleave even synchronous submissions.
                        // Do not introduce a leftover candidate after that input cleared the queue.
                        if (generation != _manualGeneration) break;
                        inFlight.Add(ObserveRuleOutputAsync(
                            _output.AnnounceAsync(message, ruleEpoch.Token).AsTask(), ruleEpoch.Token));
                    }
                }
            }

            await Task.WhenAll(inFlight).WaitAsync(processing.Token).ConfigureAwait(false);
        }
        catch
        {
            try
            {
                // On exit/failure an active critical native call must not hold the
                // joint lifecycle open until the user presses another key.
                if (inFlight.Any(operation => !operation.IsCompleted))
                    await _output.StopAsync().ConfigureAwait(false);
            }
            finally { await CancelPendingAsync(processing, moveNext, inFlight).ConfigureAwait(false); }
            throw;
        }
        finally { ruleEpoch.Dispose(); connectionEpoch.Dispose(); eventEpoch.Dispose(); }
    }

    private static void RenewEpoch(ref CancellationTokenSource epoch, CancellationToken lifetime)
    {
        epoch.Cancel();
        epoch.Dispose();
        epoch = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
    }

    private ulong CaptureGeneration() { lock (_dispatchGate) return _manualGeneration; }

    private void SubmitConnection(Announcement? message, CancellationToken epoch, List<Task> inFlight, ulong generation)
    {
        if (message is null || !_outputGuard.IsOutputAllowed) return;
        lock (_dispatchGate)
        {
            if (generation != _manualGeneration) return;
            inFlight.Add(ObserveRuleOutputAsync(_output.AnnounceAsync(message, epoch).AsTask(), epoch));
        }
    }

    private static async Task ObserveRuleOutputAsync(Task output, CancellationToken epochToken)
    {
        try { await output.ConfigureAwait(false); }
        catch (OperationCanceledException) when (epochToken.IsCancellationRequested) { }
    }

    private async ValueTask RunCommandsAsync(
        IAsyncEnumerable<HotkeyCommand> commands,
        CancellationToken cancellationToken)
    {

        using var processing = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        List<Task> inFlight = [];
        Task<bool>? moveNext = null;
        await using var enumerator = commands.GetAsyncEnumerator(processing.Token);
        try
        {
            while (true)
            {
                moveNext = enumerator.MoveNextAsync().AsTask();
                var hasNext = await WaitForInputAsync(moveNext, inFlight).ConfigureAwait(false);
                if (!hasNext)
                {
                    await ObserveCompletedAsync(inFlight).ConfigureAwait(false);
                    break;
                }

                var command = enumerator.Current;
                if (command == HotkeyCommand.StopSpeech)
                {
                    await ExecuteAsync(command, processing.Token);
                    await ObserveCompletedAsync(inFlight).ConfigureAwait(false);
                    continue;
                }

                await ObserveCompletedAsync(inFlight).ConfigureAwait(false);
                inFlight.Add(ExecuteAsync(command, processing.Token).AsTask());
            }

            await Task.WhenAll(inFlight).ConfigureAwait(false);
        }
        catch
        {
            await CancelPendingAsync(processing, moveNext, inFlight).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<bool> WaitForInputAsync(Task<bool> moveNext, List<Task> inFlight)
    {
        while (!moveNext.IsCompleted && inFlight.Count > 0)
        {
            var completed = await Task.WhenAny([moveNext, .. inFlight]).ConfigureAwait(false);
            if (ReferenceEquals(completed, moveNext)) break;
            inFlight.Remove(completed);
            await completed.ConfigureAwait(false);
        }
        return await moveNext.ConfigureAwait(false);
    }

    private static async Task CancelPendingAsync(CancellationTokenSource processing, Task<bool>? moveNext, List<Task> inFlight)
    {
        processing.Cancel();
        if (moveNext is not null)
        {
            try { await moveNext.ConfigureAwait(false); }
            catch (Exception exception) when (exception is not OutOfMemoryException) { }
        }
        try { await Task.WhenAll(inFlight).ConfigureAwait(false); }
        catch (Exception exception) when (exception is not OutOfMemoryException) { }
    }

    private static async Task ObserveCompletedAsync(List<Task> inFlight)
    {
        for (var index = 0; index < inFlight.Count;)
        {
            var operation = inFlight[index];
            if (!operation.IsCompleted)
            {
                index++;
                continue;
            }

            inFlight.RemoveAt(index);
            await operation.ConfigureAwait(false);
        }
    }

    public async ValueTask ExecuteAsync(
        HotkeyCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command == HotkeyCommand.StopSpeech)
        {
            ValueTask stop;
            lock (_dispatchGate)
            {
                _manualGeneration++;
                stop = _output.StopAsync(cancellationToken);
            }
            await stop;
            return;
        }

        if (!_outputGuard.IsOutputAllowed)
        {
            return;
        }

        ValueTask announcement;
        CancellationToken epoch;
        CancellationTokenSource linked;
        lock (_dispatchGate)
        {
            // Only the "nearest road" query uses the clipboard; a locked screen never gets here.
            var message = CommandHandler.Execute(command, _telemetry.Current, _language, _units, _serviceMap, _copyText);
            _manualGeneration++;
            epoch = _queryEpoch?.Token ?? CancellationToken.None;
            linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, epoch);
            try { announcement = _output.AnnounceAsync(message, linked.Token); }
            catch { linked.Dispose(); throw; }
        }
        using (linked)
        {
            try { await announcement; }
            catch (OperationCanceledException) when (epoch.IsCancellationRequested && !cancellationToken.IsCancellationRequested) { }
        }
    }

    private sealed class AllowOutputGuard : IOutputGuard
    {
        internal static AllowOutputGuard Instance { get; } = new();

        public bool IsOutputAllowed => true;
    }
}
