using HaulCue.Core;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;

namespace HaulCue.App;

internal interface INvdaControllerClientNative
{
    int TestIfRunning();

    int CancelSpeech();

    int SpeakText(string text);

    int SpeakSsml(
        string ssml,
        int symbolLevel,
        int priority,
        byte asynchronous);
}

internal sealed class NvdaControllerClient : ISpeechBackend
{
    private const int ErrorCancelled = 1223;
    private const int ErrorTimeout = 1460;

    // Not a Windows code: a cancellation superseded the call before NVDA saw it,
    // so its outcome says nothing about whether NVDA answers.
    private const int SupersededBeforeNvda = -1;
    private const int SymbolLevelUnchanged = -1;
    private const int SpeechPriorityNormal = 0;
    private const int SpeechPriorityNow = 2;
    private static readonly TimeSpan DefaultCriticalSpeechTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DefaultNoncriticalSpeechTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DefaultCancellationAttemptTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DefaultLateCancellationRetryInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan AdmissionCancellationRetryInterval =
        TimeSpan.FromMilliseconds(25);
    private readonly INvdaControllerClientNative native;
    private readonly TimeSpan criticalSpeechTimeout;
    private readonly TimeSpan noncriticalSpeechTimeout;
    private readonly TimeSpan cancellationAttemptTimeout;
    private readonly TimeSpan lateCancellationRetryInterval;
    private readonly TaskScheduler speechCallScheduler;
    private readonly Action? beforeNativeSpeechCall;
    private readonly SpeechPathState speechPath;
    private readonly object lateCancellationGuardGate = new();
    private readonly SemaphoreSlim cancellationGate = new(1, 1);
    private readonly SemaphoreSlim speechAdmissionGate = new(1, 1);
    private long cancellationGeneration;
    private bool lateCancellationGuardActive;
    private int overdueCancellations;

    public NvdaControllerClient()
        : this(PInvokeController.Instance)
    {
    }

    // See SpeechPathState for the contract of availabilityChanged.
    internal NvdaControllerClient(Action<bool, int?> availabilityChanged)
        : this(PInvokeController.Instance, availabilityChanged: availabilityChanged)
    {
    }

    internal NvdaControllerClient(
        INvdaControllerClientNative native,
        TimeSpan? criticalSpeechTimeout = null,
        TimeSpan? cancellationAttemptTimeout = null,
        TimeSpan? noncriticalSpeechTimeout = null,
        TaskScheduler? speechCallScheduler = null,
        Action? beforeNativeSpeechCall = null,
        TimeSpan? lateCancellationRetryInterval = null,
        Action<bool, int?>? availabilityChanged = null)
    {
        ArgumentNullException.ThrowIfNull(native);
        this.native = native;
        this.criticalSpeechTimeout = criticalSpeechTimeout ?? DefaultCriticalSpeechTimeout;
        this.noncriticalSpeechTimeout =
            noncriticalSpeechTimeout ?? DefaultNoncriticalSpeechTimeout;
        this.cancellationAttemptTimeout =
            cancellationAttemptTimeout ?? DefaultCancellationAttemptTimeout;
        this.lateCancellationRetryInterval =
            lateCancellationRetryInterval ?? DefaultLateCancellationRetryInterval;
        this.speechCallScheduler = speechCallScheduler ?? TaskScheduler.Default;
        this.beforeNativeSpeechCall = beforeNativeSpeechCall;
        speechPath = new SpeechPathState(availabilityChanged);
        if (this.criticalSpeechTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(criticalSpeechTimeout),
                this.criticalSpeechTimeout,
                "The critical speech timeout must be positive.");
        }

        if (this.noncriticalSpeechTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(noncriticalSpeechTimeout),
                this.noncriticalSpeechTimeout,
                "The noncritical speech timeout must be positive.");
        }

        if (this.cancellationAttemptTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cancellationAttemptTimeout),
                this.cancellationAttemptTimeout,
                "The cancellation attempt timeout must be positive.");
        }

        if (this.lateCancellationRetryInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lateCancellationRetryInterval),
                this.lateCancellationRetryInterval,
                "The late cancellation retry interval must be positive.");
        }
    }

    // True from a failed or unfinished call until NVDA has confirmed a cancellation.
    internal bool IsSpeechPathClosed => speechPath.IsClosed(out _);

    // How many failures have closed the path so far. A confirming cancellation
    // only opens the path if this has not changed since it began.
    internal long SpeechPathFailureCount => speechPath.ObserveFailures();

    public void EnsureAvailable()
    {
        ThrowIfFailed(native.TestIfRunning(), "NVDA is not available.");
    }

    public void CancelSpeech()
    {
        CancelSpeechAsync().GetAwaiter().GetResult();
    }

    public ValueTask SpeakAsync(
        string text,
        MessagePriority priority,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        cancellationToken.ThrowIfCancellationRequested();
        if (speechPath.IsClosed(out var closingFailureCode))
        {
            throw new SpeechUnavailableException(
                "NVDA speech stays closed until NVDA confirms a cancellation.",
                closingFailureCode);
        }

        var generation = Volatile.Read(ref cancellationGeneration);
        return priority switch
        {
            MessagePriority.Critical => new ValueTask(
                SpeakUntilFinishedAsync(text, generation, SpeechPriorityNow, cancellationToken)),
            // Guidance queues behind running speech instead of cutting it off, but
            // HaulCue has to know when it has ended to keep other messages behind it.
            MessagePriority.Guidance => new ValueTask(
                SpeakUntilFinishedAsync(text, generation, SpeechPriorityNormal, cancellationToken)),
            _ => new ValueTask(SpeakNoncriticalAsync(text, generation)),
        };
    }

    private async Task SpeakNoncriticalAsync(string text, long generation)
    {
        var nativeCall = Task.Factory.StartNew(
            () => InvokeSpeechIfCurrent(
                generation,
                () => native.SpeakText(text)),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            speechCallScheduler);

        int result;
        try
        {
            result = await nativeCall
                .WaitAsync(noncriticalSpeechTimeout)
                .ConfigureAwait(false);
        }
        catch (TimeoutException timeout)
        {
            speechPath.Close(ErrorTimeout);
            await TryCancelAfterTimeoutAsync().ConfigureAwait(false);
            throw new SpeechUnavailableException(
                "NVDA did not accept the message within the safety timeout.",
                ErrorTimeout,
                timeout);
        }

        CompleteSpeech(result, "NVDA could not speak the message.");
    }

    // The synchronous call returns when NVDA has spoken the message or cancelled it.
    private async Task SpeakUntilFinishedAsync(
        string text,
        long generation,
        int nvdaSpeechPriority,
        CancellationToken cancellationToken)
    {
        var escapedText = SecurityElement.Escape(text) ?? string.Empty;
        var ssml = $"<speak>{escapedText}</speak>";
        var nativeCall = Task.Factory.StartNew(
            () => InvokeSpeechIfCurrent(
                generation,
                () => native.SpeakSsml(
                    ssml,
                    SymbolLevelUnchanged,
                    nvdaSpeechPriority,
                    asynchronous: 0)),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            speechCallScheduler);

        int result;
        try
        {
            result = await nativeCall
                .WaitAsync(criticalSpeechTimeout, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TimeoutException timeout)
        {
            speechPath.Close(ErrorTimeout);
            await TryCancelAfterTimeoutAsync().ConfigureAwait(false);

            throw new SpeechUnavailableException(
                "NVDA did not finish the message within the safety timeout.",
                ErrorTimeout,
                timeout);
        }

        CompleteSpeech(result, "NVDA could not speak the message to its end.");
    }

    private async Task TryCancelAfterTimeoutAsync()
    {
        try
        {
            await CancelSpeechAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
        }
    }

    private async Task CancelSpeechAsync()
    {
        Interlocked.Increment(ref cancellationGeneration);
        var admissionTimer = Stopwatch.StartNew();
        bool admitted;
        try
        {
            await CancelNativeOnceAsync().ConfigureAwait(false);
            admitted = await EnterSpeechAdmissionWithCancellationAsync(admissionTimer)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            speechPath.Close(FailureCode(exception));
            StartLateCancellationGuard();
            throw;
        }

        if (!admitted)
        {
            speechPath.Close(ErrorTimeout);
            StartLateCancellationGuard();
            throw new SpeechUnavailableException(
                "NVDA speech admission did not close within the safety timeout.",
                ErrorTimeout);
        }

        try
        {
            var observedFailures = speechPath.ObserveFailures();
            await CancelNativeOnceAsync().ConfigureAwait(false);
            speechPath.ConfirmCancellation(observedFailures);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            speechPath.Close(FailureCode(exception));
            StartLateCancellationGuard();
            throw;
        }
        finally
        {
            // The closed path, not the admission, keeps new speech out between
            // attempts: speech handed in earlier carries an older generation,
            // and a call still inside NVDA holds the admission itself.
            speechAdmissionGate.Release();
        }

        // A failure reported meanwhile keeps the path closed; make sure it is still guarded.
        if (speechPath.IsClosed(out _))
        {
            StartLateCancellationGuard();
        }
    }

    private void StartLateCancellationGuard()
    {
        lock (lateCancellationGuardGate)
        {
            // The guard does not leave while the path is closed, so one is enough.
            if (lateCancellationGuardActive)
            {
                return;
            }

            lateCancellationGuardActive = true;
        }

        _ = Task.Run(GuardLateSpeechStartAsync);
    }

    // Keeps cancelling until NVDA confirms one while no older speech call can
    // still be inside NVDA, then opens the speech path again. A stop or a query
    // may open the path first; the guard then leaves without another cancel,
    // which would interrupt the speech started since.
    private async Task GuardLateSpeechStartAsync()
    {
        while (true)
        {
            lock (lateCancellationGuardGate)
            {
                // Decided under the gate that starts the guard, so a failure
                // reported right now either sees this guard or starts a new one.
                if (!speechPath.IsClosed(out _))
                {
                    lateCancellationGuardActive = false;
                    return;
                }
            }

            if (!await speechAdmissionGate
                .WaitAsync(AdmissionCancellationRetryInterval)
                .ConfigureAwait(false))
            {
                // An older speech call is still inside NVDA. The path is checked
                // again first; only the instant between that check and this call
                // is left in which a cancel could still reach newly opened speech.
                if (speechPath.IsClosed(out _))
                {
                    try
                    {
                        await CancelNativeOnceAsync().ConfigureAwait(false);
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        // Deliberately not reported as a new failure. This cancel
                        // only nudges the call that holds the admission and never
                        // opens the path. If the holder is another caller whose
                        // cancellation NVDA has just confirmed, closing the path
                        // here would make the guard cancel the speech started since.
                        // While this nudge itself is stuck inside NVDA, no other
                        // cancellation can run, so nothing can open the path either.
                    }
                }

                continue;
            }

            var retryNow = false;
            try
            {
                // The path opens only under the admission held here, so it
                // cannot open between this check and the cancellation.
                if (speechPath.IsClosed(out _))
                {
                    var observedFailures = speechPath.ObserveFailures();
                    await CancelNativeOnceAsync().ConfigureAwait(false);
                    speechPath.ConfirmCancellation(observedFailures);
                }

                retryNow = true;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                speechPath.Close(FailureCode(exception));
            }
            finally
            {
                speechAdmissionGate.Release();
            }

            if (!retryNow)
            {
                await Task.Delay(lateCancellationRetryInterval).ConfigureAwait(false);
            }
        }
    }

    private void CompleteSpeech(int result, string failureMessage)
    {
        if (result == SupersededBeforeNvda)
        {
            return;
        }

        // 1223 means NVDA took the message and it was interrupted there.
        if (result is 0 or ErrorCancelled)
        {
            speechPath.MessageAccepted();
            return;
        }

        // NVDA refused the message, so nothing was handed over that could
        // still start late. The message is lost; the path stays open.
        speechPath.MessageRefused(result);
        throw new SpeechUnavailableException(failureMessage, result);
    }

    private static int FailureCode(Exception exception)
        => exception is SpeechUnavailableException unavailable
            ? unavailable.NativeErrorCode
            : exception.HResult;

    private async Task<bool> EnterSpeechAdmissionWithCancellationAsync(Stopwatch timer)
    {
        while (true)
        {
            if (speechAdmissionGate.Wait(0))
            {
                return true;
            }

            var remaining = cancellationAttemptTimeout - timer.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                return false;
            }

            var retryDelay = remaining < AdmissionCancellationRetryInterval
                ? remaining
                : AdmissionCancellationRetryInterval;
            if (await speechAdmissionGate.WaitAsync(retryDelay).ConfigureAwait(false))
            {
                return true;
            }

            remaining = cancellationAttemptTimeout - timer.Elapsed;
            if (remaining > TimeSpan.Zero)
            {
                await CancelNativeOnceAsync(remaining).ConfigureAwait(false);
            }
        }
    }

    private int InvokeSpeechIfCurrent(long generation, Func<int> invokeNative)
    {
        speechAdmissionGate.Wait();
        try
        {
            if (generation != Volatile.Read(ref cancellationGeneration))
            {
                return SupersededBeforeNvda;
            }

            beforeNativeSpeechCall?.Invoke();
            if (generation != Volatile.Read(ref cancellationGeneration))
            {
                return SupersededBeforeNvda;
            }

            return invokeNative();
        }
        finally
        {
            speechAdmissionGate.Release();
        }
    }

    // Reports a failure only by throwing. The caller decides whether it closes
    // the speech path, so that one failure is counted there exactly once.
    private async Task CancelNativeOnceAsync(TimeSpan? attemptTimeout = null)
    {
        var attemptWindow = attemptTimeout ?? cancellationAttemptTimeout;
        if (Volatile.Read(ref overdueCancellations) > 0)
        {
            // An earlier cancellation is still stuck inside NVDA beyond its
            // limit. Waiting the full window behind it again for every further
            // stop would only delay the keys pressed meanwhile.
            throw new SpeechUnavailableException(
                "NVDA is still processing an earlier cancellation request.",
                ErrorTimeout);
        }

        var entered = await cancellationGate
            .WaitAsync(attemptWindow)
            .ConfigureAwait(false);
        if (!entered)
        {
            throw new SpeechUnavailableException(
                "NVDA did not accept the cancellation request within the safety timeout.",
                ErrorTimeout);
        }

        Task<int> nativeCall;
        try
        {
            nativeCall = Task.Factory.StartNew(
                native.CancelSpeech,
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }
        catch
        {
            cancellationGate.Release();
            throw;
        }

        _ = nativeCall.ContinueWith(
            static (_, state) => ((SemaphoreSlim)state!).Release(),
            cancellationGate,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        int result;
        try
        {
            result = await nativeCall
                .WaitAsync(attemptWindow)
                .ConfigureAwait(false);
        }
        catch (TimeoutException timeout)
        {
            Interlocked.Increment(ref overdueCancellations);
            _ = nativeCall.ContinueWith(
                static (_, state) => Interlocked.Decrement(
                    ref ((NvdaControllerClient)state!).overdueCancellations),
                this,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            throw new SpeechUnavailableException(
                "NVDA did not finish the cancellation request within the safety timeout.",
                ErrorTimeout,
                timeout);
        }

        if (result != 0)
        {
            throw new SpeechUnavailableException("NVDA speech could not be stopped.", result);
        }
    }

    private static void ThrowIfFailed(int result, string message)
    {
        if (result != 0)
        {
            throw new Win32Exception(result, message);
        }
    }

    private sealed class PInvokeController : INvdaControllerClientNative
    {
        private const string LibraryName = "nvdaControllerClient.dll";

        internal static PInvokeController Instance { get; } = new();

        public int TestIfRunning() => NativeMethods.TestIfRunning();

        public int CancelSpeech() => NativeMethods.CancelSpeech();

        public int SpeakText(string text) => NativeMethods.SpeakText(text);

        public int SpeakSsml(
            string ssml,
            int symbolLevel,
            int priority,
            byte asynchronous)
            => NativeMethods.SpeakSsml(ssml, symbolLevel, priority, asynchronous);

        // Only the pinned copy shipped next to HaulCue may be loaded, never one
        // found through the current directory or PATH.
        private static class NativeMethods
        {
            [DllImport(LibraryName, EntryPoint = "nvdaController_testIfRunning", ExactSpelling = true)]
            [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
            internal static extern int TestIfRunning();

            [DllImport(LibraryName, EntryPoint = "nvdaController_cancelSpeech", ExactSpelling = true)]
            [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
            internal static extern int CancelSpeech();

            [DllImport(
                LibraryName,
                EntryPoint = "nvdaController_speakText",
                ExactSpelling = true,
                CharSet = CharSet.Unicode)]
            [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
            internal static extern int SpeakText(string text);

            [DllImport(
                LibraryName,
                EntryPoint = "nvdaController_speakSsml",
                ExactSpelling = true,
                CharSet = CharSet.Unicode)]
            [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
            internal static extern int SpeakSsml(
                string ssml,
                int symbolLevel,
                int priority,
                byte asynchronous);
        }
    }
}
