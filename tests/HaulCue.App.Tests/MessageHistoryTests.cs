using HaulCue.Core;

namespace HaulCue.App.Tests;

public sealed class MessageHistoryTests
{
    [Fact]
    public async Task Written_message_survives_a_speech_backend_failure()
    {
        var history = new MessageHistory(new Guard());
        var backend = new WrittenSpeechBackend(new FailingSpeech(), history);
        await Assert.ThrowsAsync<InvalidOperationException>(() => backend.SpeakAsync("Sprachtest", MessagePriority.Manual).AsTask());
        Assert.Equal("Sprachtest", history.Read());
    }

    [Fact]
    public void History_is_bounded_and_cleared_after_a_protected_desktop()
    {
        var guard = new Guard();
        var history = new MessageHistory(guard);
        for (var i = 0; i < 101; i++) history.Add($"Message {i:D3}");
        Assert.DoesNotContain("Message 000", history.Read());
        Assert.Contains("Message 100", history.Read());
        guard.Allowed = false;
        history.Add("secret");
        Assert.Equal("", history.Read());
        guard.Allowed = true;
        Assert.Equal("", history.Read());
        history.Add(new string('x', 10000));
        Assert.Equal(4001, history.Read().Length);
        guard.Generation++;
        Assert.Equal("", history.Read());
    }

    [Fact]
    public void Latest_message_changes_its_version_when_added_or_cleared()
    {
        var guard = new Guard();
        var history = new MessageHistory(guard);
        var empty = history.Latest();
        history.Add("eins");
        history.Add("zwei");
        var latest = history.Latest();
        Assert.Equal("zwei", latest.Text);
        Assert.NotEqual(empty.Version, latest.Version);
        Assert.Equal(latest, history.Latest());
        guard.Generation++;
        Assert.Equal("", history.Latest().Text);
        Assert.NotEqual(latest.Version, history.Latest().Version);
    }

    private sealed class Guard : IContinuouslyMonitoredOutputGuard
    {
        public bool Allowed { get; set; } = true;
        public long Generation { get; set; }
        public bool IsOutputAllowed => Allowed;
        public long SuppressionGeneration => Generation;
    }

    private sealed class FailingSpeech : ISpeechBackend
    {
        public void EnsureAvailable() { }
        public void CancelSpeech() { }
        public ValueTask SpeakAsync(string text, MessagePriority priority, CancellationToken cancellationToken = default)
            => ValueTask.FromException(new InvalidOperationException("synthetic unavailable speech"));
    }
}
