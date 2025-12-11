namespace HaulCue.App.Tests;

// A synthetic native NVDA controller whose answers a test can change while it runs.
internal sealed class ScriptedNvda : INvdaControllerClientNative
{
    private readonly Lock gate = new();
    private readonly List<string> spoken = [];
    private readonly ManualResetEventSlim releaseHungCalls = new(false);
    private readonly ManualResetEventSlim releaseSpeech = new(false);
    private int cancelCalls;
    private int successfulCancels;
    private int rejectedCancels;
    private int speechCallsStarted;

    public volatile int CancelResult;

    public volatile int SpeakResult;

    public volatile bool HangCancel;

    // A speech call stays inside NVDA, as a spoken critical message does, until released.
    public volatile bool HoldSpeech;

    public IReadOnlyList<string> Spoken
    {
        get { lock (gate) return [.. spoken]; }
    }

    public int CancelCalls => Volatile.Read(ref cancelCalls);

    public int SuccessfulCancels => Volatile.Read(ref successfulCancels);

    // Cancel calls that have already returned an error code.
    public int RejectedCancels => Volatile.Read(ref rejectedCancels);

    public int SpeechCallsStarted => Volatile.Read(ref speechCallsStarted);

    public int TestIfRunning() => 0;

    public int CancelSpeech()
    {
        Interlocked.Increment(ref cancelCalls);
        if (HangCancel) releaseHungCalls.Wait(TimeSpan.FromSeconds(10));
        var result = CancelResult;
        if (result == 0) Interlocked.Increment(ref successfulCancels);
        else Interlocked.Increment(ref rejectedCancels);
        return result;
    }

    public int SpeakText(string text) => Speak(text);

    public int SpeakSsml(string ssml, int symbolLevel, int priority, byte asynchronous) => Speak(ssml);

    public void ReleaseHungCalls()
    {
        HangCancel = false;
        releaseHungCalls.Set();
    }

    public void ReleaseSpeech()
    {
        HoldSpeech = false;
        releaseSpeech.Set();
    }

    public Task WaitForCancelCallsAsync(int count)
        => WaitUntilAsync(() => CancelCalls >= count, "NVDA did not receive the expected cancel call.");

    public Task WaitForRejectedCancelsAsync(int count)
        => WaitUntilAsync(() => RejectedCancels >= count, "NVDA did not reject the expected cancel call.");

    public Task WaitForSpeechCallsAsync(int count)
        => WaitUntilAsync(() => SpeechCallsStarted >= count, "NVDA did not receive the expected speech call.");

    private static async Task WaitUntilAsync(Func<bool> reached, string failure)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!reached())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(5), failure);
            await Task.Delay(5);
        }
    }

    private int Speak(string text)
    {
        Interlocked.Increment(ref speechCallsStarted);
        if (HoldSpeech) releaseSpeech.Wait(TimeSpan.FromSeconds(10));
        var result = SpeakResult;
        if (result == 0)
        {
            lock (gate) spoken.Add(text);
        }

        return result;
    }
}
