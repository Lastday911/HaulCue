using HaulCue.Core;

namespace HaulCue.App;

// Both operations complete normally when the screen reader does not answer at
// runtime: the message is then lost, never queued for later. Any other failure
// is a defect and is passed on to the caller.
public interface IAnnouncementOutput
{
    ValueTask AnnounceAsync(
        Announcement announcement,
        CancellationToken cancellationToken = default);

    ValueTask StopAsync(CancellationToken cancellationToken = default);

}

// After startup, a backend reports a screen reader that rejects a call, does
// not finish it in time or has not yet confirmed a cancellation only through
// SpeechUnavailableException.
internal interface ISpeechBackend
{
    void EnsureAvailable();

    void CancelSpeech();

    ValueTask SpeakAsync(
        string text,
        MessagePriority priority,
        CancellationToken cancellationToken = default);
}

internal sealed class SpeechUnavailableException(
    string message,
    int nativeErrorCode,
    Exception? innerException = null) : Exception(message, innerException)
{
    // The Windows error code the screen reader returned, or ERROR_TIMEOUT (1460).
    public int NativeErrorCode { get; } = nativeErrorCode;
}

internal sealed class AnnouncementQueue : IAnnouncementOutput, IDisposable, IAsyncDisposable
{
    private static readonly TimeSpan OutputGuardPollInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan CancellationGatePollInterval = TimeSpan.FromMilliseconds(25);
    private readonly ISpeechBackend backend;
    private readonly IOutputGuard outputGuard;
    private readonly TaskScheduler cancellationScheduler;
    private readonly object gate = new();
    private readonly object backendGate = new();
    private readonly Queue<PendingAnnouncement>[] pending =
        Enumerable.Range(0, Enum.GetValues<MessagePriority>().Length)
            .Select(_ => new Queue<PendingAnnouncement>())
            .ToArray();
    private readonly SemaphoreSlim available = new(0);
    private readonly CancellationTokenSource shutdown = new();
    private readonly HashSet<Task> cancellationTasks = [];
    private readonly Task worker;
    private readonly Task outputGuardMonitor;
    private MessagePriority? currentNvdaPriority;
    private MessagePriority? unboundedNvdaPriority;
    private PendingAnnouncement? activeItem;
    private long speechCancellationSequence;
    private int cancellationOperations;
    private bool secureCancellationPending;
    private bool disposed;

    public AnnouncementQueue(
        ISpeechBackend backend,
        IOutputGuard outputGuard,
        TaskScheduler? cancellationScheduler = null)
    {
        ArgumentNullException.ThrowIfNull(backend);
        ArgumentNullException.ThrowIfNull(outputGuard);
        this.backend = backend;
        this.outputGuard = outputGuard;
        this.cancellationScheduler = cancellationScheduler ?? TaskScheduler.Default;
        worker = Task.Run(ProcessAsync);
        if (outputGuard is IContinuouslyMonitoredOutputGuard)
        {
            var outputAllowed = IsOutputAllowed();
            outputGuardMonitor = Task.Run(() => MonitorOutputGuardAsync(outputAllowed));
        }
        else
        {
            outputGuardMonitor = Task.CompletedTask;
        }
    }

    public ValueTask AnnounceAsync(
        Announcement announcement,
        CancellationToken cancellationToken = default)
        => AnnounceAsync(announcement, reportUnavailable: false, cancellationToken);

    // reportUnavailable is for a caller that tells the user about the lost
    // message itself, such as the NVDA test: it receives SpeechUnavailableException.
    internal ValueTask AnnounceAsync(
        Announcement announcement,
        bool reportUnavailable,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(announcement);
        ArgumentException.ThrowIfNullOrWhiteSpace(announcement.Text);
        if (!Enum.IsDefined(announcement.Priority))
        {
            throw new ArgumentOutOfRangeException(
                nameof(announcement),
                announcement.Priority,
                "Unsupported announcement priority.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!IsOutputAllowed())
        {
            return ValueTask.CompletedTask;
        }

        PendingAnnouncement item;
        bool cancelSpeech;
        long cancellationSequence = 0;
        MessagePriority? interruptedCurrentPriority = null;
        MessagePriority? interruptedUnboundedPriority = null;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            item = new PendingAnnouncement(announcement, cancellationToken, reportUnavailable);
            if (announcement.Priority == MessagePriority.Manual)
            {
                SupersedePendingNonCritical();
            }

            SupersedeActiveForIncoming(announcement.Priority);

            cancelSpeech = ShouldInterruptCurrentSpeech(announcement.Priority);
            if (cancelSpeech)
            {
                BeginCancellationUnderLock();
                cancellationSequence = ++speechCancellationSequence;
                interruptedCurrentPriority = currentNvdaPriority;
                interruptedUnboundedPriority = unboundedNvdaPriority;
            }
            else
            {
                if (announcement.Priority == MessagePriority.Manual)
                {
                    item.RequireCancellationBeforeDispatch();
                }

                item.MarkReadyForDispatch();
            }

            pending[(int)announcement.Priority].Enqueue(item);
            available.Release();
            if (cancelSpeech)
            {
                ScheduleCancellationUnderLock(
                    item,
                    cancellationSequence,
                    interruptedCurrentPriority,
                    interruptedUnboundedPriority);
            }
        }

        return new ValueTask(item.Completion.Task);
    }

    private void ScheduleCancellationUnderLock(
        PendingAnnouncement item,
        long cancellationSequence,
        MessagePriority? interruptedCurrentPriority,
        MessagePriority? interruptedUnboundedPriority)
    {
        var operation = Task.Factory.StartNew(
            () => CancelBeforeDispatch(
                item,
                cancellationSequence,
                interruptedCurrentPriority,
                interruptedUnboundedPriority),
            CancellationToken.None,
            TaskCreationOptions.DenyChildAttach,
            cancellationScheduler);
        cancellationTasks.Add(operation);
        _ = operation.ContinueWith(
            completed =>
            {
                lock (gate)
                {
                    cancellationTasks.Remove(completed);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void CancelBeforeDispatch(
        PendingAnnouncement item,
        long cancellationSequence,
        MessagePriority? interruptedCurrentPriority,
        MessagePriority? interruptedUnboundedPriority)
    {
        try
        {
            while (true)
            {
                lock (gate)
                {
                    if (RetireStaleCancellationUnderLock(item, cancellationSequence))
                    {
                        return;
                    }
                }

                if (Monitor.TryEnter(backendGate, CancellationGatePollInterval))
                {
                    break;
                }
            }

            try
            {
                lock (gate)
                {
                    if (RetireStaleCancellationUnderLock(item, cancellationSequence))
                    {
                        return;
                    }
                }

                backend.CancelSpeech();
            }
            finally
            {
                Monitor.Exit(backendGate);
            }

            lock (gate)
            {
                EndCancellationUnderLock();
                if (disposed)
                {
                    item.Fail(new ObjectDisposedException(nameof(AnnouncementQueue)));
                }
                else if (!item.Completion.Task.IsCompleted)
                {
                    currentNvdaPriority = null;
                    unboundedNvdaPriority = null;
                    item.MarkReadyForDispatch();
                }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            lock (gate)
            {
                EndCancellationUnderLock();
                if (!disposed
                    && !secureCancellationPending
                    && cancellationSequence == speechCancellationSequence)
                {
                    currentNvdaPriority ??= interruptedCurrentPriority;
                    unboundedNvdaPriority ??= interruptedUnboundedPriority;
                }
            }

            item.Reject(exception);
        }
    }

    private bool RetireStaleCancellationUnderLock(
        PendingAnnouncement item,
        long cancellationSequence)
    {
        if (!disposed
            && !item.Completion.Task.IsCompleted
            && cancellationSequence == speechCancellationSequence)
        {
            return false;
        }

        EndCancellationUnderLock();
        if (!item.Completion.Task.IsCompleted)
        {
            item.MarkReadyForDispatch();
        }

        return true;
    }

    public ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            SupersedeAllPending();
            activeItem?.Supersede();
            currentNvdaPriority = null;
            unboundedNvdaPriority = null;
            BeginCancellationUnderLock();
            speechCancellationSequence++;
        }

        try
        {
            lock (backendGate)
            {
                backend.CancelSpeech();
            }
        }
        catch (SpeechUnavailableException)
        {
            // HaulCue's own messages are already discarded above. The backend
            // admits no new speech until NVDA has confirmed a cancellation.
        }
        finally
        {
            lock (gate)
            {
                EndCancellationUnderLock();
            }
        }

        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        bool cancelActiveSpeech;
        Task[] cancellationTasksToWait;
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            cancelActiveSpeech = currentNvdaPriority is not null
                || unboundedNvdaPriority is not null
                || secureCancellationPending
                || cancellationOperations > 0;
            SupersedeAllPending();
            activeItem?.Supersede();
            currentNvdaPriority = null;
            unboundedNvdaPriority = null;
            if (cancelActiveSpeech)
            {
                BeginCancellationUnderLock();
                speechCancellationSequence++;
            }

            cancellationTasksToWait = [.. cancellationTasks];
        }

        shutdown.Cancel();
        available.Release();
        if (cancelActiveSpeech)
        {
            try
            {
                lock (backendGate)
                {
                    backend.CancelSpeech();
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // Shutdown must still finish if NVDA disappeared after startup.
            }
            finally
            {
                lock (gate)
                {
                    EndCancellationUnderLock();
                }
            }
        }

        try
        {
            await Task.WhenAll(
                    worker,
                    outputGuardMonitor,
                    Task.WhenAll(cancellationTasksToWait))
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        available.Dispose();
        shutdown.Dispose();
    }

    public void Dispose()
    {
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private async Task ProcessAsync()
    {
        while (true)
        {
            await available.WaitAsync(shutdown.Token).ConfigureAwait(false);
            PendingAnnouncement? item;
            lock (gate)
            {
                item = DequeueNext();
                if (item is not null)
                {
                    activeItem = item;
                }
            }

            if (item is null)
            {
                continue;
            }

            await item.WaitUntilReadyAsync(shutdown.Token).ConfigureAwait(false);

            if (item.Completion.Task.IsCompleted)
            {
                item.StopAcceptingCancellation();
                ClearActive(item);
                continue;
            }

            var outputAllowed = IsOutputAllowed();
            if (!outputAllowed)
            {
                item.Supersede();
                ClearActive(item);
                continue;
            }

            ValueTask speech = default;
            bool dispatch = false;
            Exception? failure = null;
            lock (backendGate)
            {
                bool cancelBeforeDispatch;
                lock (gate)
                {
                    cancelBeforeDispatch = !item.Completion.Task.IsCompleted
                        && (item.RequiresCancellationBeforeDispatch
                            || ShouldInterruptTrackedSpeech(
                                item.Announcement.Priority));
                    if (cancelBeforeDispatch)
                    {
                        BeginCancellationUnderLock();
                        speechCancellationSequence++;
                    }
                }

                if (cancelBeforeDispatch)
                {
                    var cancellationSucceeded = false;
                    try
                    {
                        backend.CancelSpeech();
                        cancellationSucceeded = true;
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        failure = exception;
                    }
                    finally
                    {
                        lock (gate)
                        {
                            EndCancellationUnderLock();
                            if (cancellationSucceeded)
                            {
                                currentNvdaPriority = null;
                                unboundedNvdaPriority = null;
                            }
                        }
                    }
                }

                item.StopAcceptingCancellation();
                lock (gate)
                {
                    if (item.Completion.Task.IsCompleted)
                    {
                        ClearActiveUnderLock(item);
                    }
                    else if (failure is null)
                    {
                        currentNvdaPriority = item.Announcement.Priority;
                        dispatch = true;
                    }
                    else
                    {
                        ClearActiveUnderLock(item);
                    }
                }

                if (dispatch)
                {
                    try
                    {
                        speech = backend.SpeakAsync(
                            item.Announcement.Text,
                            item.Announcement.Priority,
                            shutdown.Token);
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        failure = exception;
                    }
                }
            }

            if (!dispatch)
            {
                if (failure is not null)
                {
                    item.Reject(failure);
                }

                continue;
            }

            if (failure is null)
            {
                try
                {
                    await speech.ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    failure = exception;
                }
            }

            lock (gate)
            {
                ClearActiveUnderLock(item);
                if (failure is null && !item.Completion.Task.IsCompleted)
                {
                    // Critical and guidance speech return only when NVDA has
                    // finished them, so nothing of them can still be speaking.
                    // Guidance also waited for everything NVDA was saying before it.
                    if (item.Announcement.Priority == MessagePriority.Guidance)
                    {
                        unboundedNvdaPriority = null;
                    }
                    else if (item.Announcement.Priority != MessagePriority.Critical)
                    {
                        unboundedNvdaPriority = HigherPriority(
                            unboundedNvdaPriority,
                            item.Announcement.Priority);
                    }

                }
            }

            if (failure is null)
            {
                item.Complete();
            }
            else
            {
                item.Reject(failure);
            }
        }
    }

    private PendingAnnouncement? DequeueNext()
    {
        foreach (var queue in pending)
        {
            if (queue.Count > 0)
            {
                return queue.Dequeue();
            }
        }

        return null;
    }

    private bool ShouldInterruptCurrentSpeech(MessagePriority incoming)
    {
        MessagePriority? dequeuedPriority = activeItem is { } item
            && !item.Completion.Task.IsCompleted
                ? item.Announcement.Priority
                : null;
        MessagePriority? pendingCriticalPriority = pending[(int)MessagePriority.Critical]
            .Any(candidate => !candidate.Completion.Task.IsCompleted)
                ? MessagePriority.Critical
                : null;
        var criticalOwnsPendingInterruption = dequeuedPriority == MessagePriority.Critical
            || pendingCriticalPriority == MessagePriority.Critical;
        var possiblyActivePriority = criticalOwnsPendingInterruption
            ? MessagePriority.Critical
            : currentNvdaPriority
                ?? dequeuedPriority
                ?? unboundedNvdaPriority;
        return ShouldInterruptPriority(
            possiblyActivePriority,
            incoming,
            interruptManualWhenIdle: true);
    }

    private bool ShouldInterruptTrackedSpeech(MessagePriority incoming)
    {
        var possiblyActivePriority = currentNvdaPriority ?? unboundedNvdaPriority;
        return ShouldInterruptPriority(
            possiblyActivePriority,
            incoming,
            interruptManualWhenIdle: false);
    }

    private static bool ShouldInterruptPriority(
        MessagePriority? possiblyActivePriority,
        MessagePriority incoming,
        bool interruptManualWhenIdle)
    {
        return possiblyActivePriority switch
        {
            null => interruptManualWhenIdle && incoming == MessagePriority.Manual,
            MessagePriority.Critical => false,
            MessagePriority.Manual => incoming is MessagePriority.Critical or MessagePriority.Manual,
            MessagePriority.ConnectionOrJob => incoming <= MessagePriority.Manual,
            MessagePriority.Automatic => incoming < MessagePriority.Automatic,
            // Only the driver's own explicit query cuts guidance off.
            MessagePriority.Guidance => incoming == MessagePriority.Manual,
            _ => false,
        };
    }

    private static MessagePriority HigherPriority(
        MessagePriority? first,
        MessagePriority second)
    {
        return first is null || second < first
            ? second
            : first.Value;
    }

    private async Task MonitorOutputGuardAsync(bool outputWasAllowed)
    {
        while (true)
        {
            await Task.Delay(OutputGuardPollInterval, shutdown.Token).ConfigureAwait(false);
            var outputAllowed = IsOutputAllowed();
            if (!outputAllowed && (outputWasAllowed || IsSecureCancellationPending()))
            {
                SuppressOutputForSecureDesktop();
            }
            else if (outputAllowed)
            {
                lock (gate)
                {
                    secureCancellationPending = false;
                }
            }

            outputWasAllowed = outputAllowed;
        }
    }

    private bool IsOutputAllowed()
    {
        try
        {
            return outputGuard.IsOutputAllowed;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }
    }

    private bool IsSecureCancellationPending()
    {
        lock (gate)
        {
            return secureCancellationPending;
        }
    }

    private void SuppressOutputForSecureDesktop()
    {
        bool cancelSpeech;
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            cancelSpeech = secureCancellationPending
                || cancellationOperations > 0
                || currentNvdaPriority is not null
                || unboundedNvdaPriority is not null;
            SupersedeAllPending();
            activeItem?.Supersede();
            currentNvdaPriority = null;
            unboundedNvdaPriority = null;
            secureCancellationPending = cancelSpeech;
            if (cancelSpeech)
            {
                BeginCancellationUnderLock();
                speechCancellationSequence++;
            }
        }

        if (!cancelSpeech)
        {
            return;
        }

        try
        {
            lock (backendGate)
            {
                backend.CancelSpeech();
            }

            lock (gate)
            {
                EndCancellationUnderLock();
                secureCancellationPending = false;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            lock (gate)
            {
                EndCancellationUnderLock();
            }

            // Retry while the secure or locked desktop remains active.
        }
    }

    private void SupersedePendingNonCritical()
    {
        for (var priority = (int)MessagePriority.Manual; priority < pending.Length; priority++)
        {
            Supersede(pending[priority]);
        }
    }

    private void SupersedeActiveForIncoming(MessagePriority incoming)
    {
        if (activeItem is { } item
            && item.Announcement.Priority != MessagePriority.Critical
            && (incoming == MessagePriority.Manual
                || (item.Announcement.Priority != MessagePriority.Guidance
                    && incoming < item.Announcement.Priority)))
        {
            item.Supersede();
        }
    }

    private void BeginCancellationUnderLock()
    {
        cancellationOperations++;
    }

    private void EndCancellationUnderLock()
    {
        cancellationOperations--;
    }

    private void SupersedeAllPending()
    {
        foreach (var queue in pending)
        {
            Supersede(queue);
        }
    }

    private static void Supersede(Queue<PendingAnnouncement> queue)
    {
        while (queue.TryDequeue(out var item))
        {
            item.Supersede();
        }
    }

    private void ClearActive(PendingAnnouncement item)
    {
        lock (gate)
        {
            ClearActiveUnderLock(item);
        }
    }

    private void ClearActiveUnderLock(PendingAnnouncement item)
    {
        if (ReferenceEquals(activeItem, item))
        {
            activeItem = null;
            currentNvdaPriority = null;
        }
    }

    private sealed class PendingAnnouncement
    {
        private readonly CancellationToken cancellationToken;
        private CancellationTokenRegistration cancellationRegistration;
        private readonly TaskCompletionSource<bool> dispatchReady =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int acceptsCancellation;

        private readonly bool reportUnavailable;

        public PendingAnnouncement(
            Announcement announcement,
            CancellationToken cancellationToken,
            bool reportUnavailable)
        {
            Announcement = announcement;
            this.cancellationToken = cancellationToken;
            this.reportUnavailable = reportUnavailable;
            if (cancellationToken.CanBeCanceled)
            {
                acceptsCancellation = 1;
                cancellationRegistration = cancellationToken.Register(
                    static state => ((PendingAnnouncement)state!).Cancel(),
                    this);
            }
        }

        public Announcement Announcement { get; }

        public bool RequiresCancellationBeforeDispatch { get; private set; }

        public TaskCompletionSource<bool> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void RequireCancellationBeforeDispatch()
        {
            RequiresCancellationBeforeDispatch = true;
        }

        public void MarkReadyForDispatch()
        {
            dispatchReady.TrySetResult(true);
        }

        public Task WaitUntilReadyAsync(CancellationToken cancellationToken)
        {
            return dispatchReady.Task.WaitAsync(cancellationToken);
        }

        public void Complete()
        {
            StopAcceptingCancellation();
            Completion.TrySetResult(true);
            MarkReadyForDispatch();
        }

        public void Supersede()
        {
            StopAcceptingCancellation();
            Completion.TrySetResult(true);
            MarkReadyForDispatch();
        }

        public void Fail(Exception exception)
        {
            StopAcceptingCancellation();
            Completion.TrySetException(exception);
            MarkReadyForDispatch();
        }

        // A screen reader that does not answer loses the message like a stop
        // would; only a caller that asked to be told sees it as a failure.
        public void Reject(Exception exception)
        {
            if (exception is SpeechUnavailableException && !reportUnavailable)
            {
                Supersede();
            }
            else
            {
                Fail(exception);
            }
        }

        public void StopAcceptingCancellation()
        {
            if (Interlocked.Exchange(ref acceptsCancellation, 0) == 1)
            {
                cancellationRegistration.Dispose();
            }
        }

        private void Cancel()
        {
            if (Volatile.Read(ref acceptsCancellation) == 1)
            {
                Completion.TrySetCanceled(cancellationToken);
                MarkReadyForDispatch();
            }
        }
    }
}
