namespace HaulCue.App.Tests;

public sealed class SpeechPathStateTests
{
    [Fact]
    public void A_failure_closes_the_path_until_a_cancellation_begun_afterwards_is_confirmed()
    {
        var path = new SpeechPathState();
        Assert.False(path.IsClosed(out _));

        path.Close(1722);
        Assert.True(path.IsClosed(out var code));
        Assert.Equal(1722, code);

        path.ConfirmCancellation(path.ObserveFailures());
        Assert.False(path.IsClosed(out _));
    }

    [Fact]
    public void A_failure_reported_while_the_cancellation_was_running_keeps_the_path_closed()
    {
        var path = new SpeechPathState();
        path.Close(1722);
        var observedBeforeCancelling = path.ObserveFailures();

        // NVDA failed again while the confirming cancellation was under way:
        // that cancellation cannot vouch for speech handed over since.
        path.Close(1460);
        path.ConfirmCancellation(observedBeforeCancelling);

        Assert.True(path.IsClosed(out var code));
        Assert.Equal(1460, code);
        path.ConfirmCancellation(path.ObserveFailures());
        Assert.False(path.IsClosed(out _));
    }

    [Fact]
    public void A_refused_message_is_reported_but_does_not_close_the_path()
    {
        List<(bool Available, int? Code)> changes = [];
        var path = new SpeechPathState((available, code) => changes.Add((available, code)));

        path.MessageRefused(1722);
        path.MessageRefused(1722);
        Assert.False(path.IsClosed(out _));
        path.MessageAccepted();
        path.MessageAccepted();

        Assert.Equal([(false, 1722), (true, null)], changes);
    }

    [Fact]
    public void Availability_is_reported_once_per_change_and_never_as_restored_while_closed()
    {
        List<(bool Available, int? Code)> changes = [];
        var path = new SpeechPathState((available, code) => changes.Add((available, code)));

        path.Close(1722);
        path.Close(1460);
        path.MessageRefused(5);
        var stale = path.ObserveFailures() - 1;
        path.ConfirmCancellation(stale);
        path.MessageAccepted();
        Assert.Equal([(false, 1722)], changes);

        path.ConfirmCancellation(path.ObserveFailures());
        path.ConfirmCancellation(path.ObserveFailures());

        Assert.Equal([(false, 1722), (true, null)], changes);
    }

    [Fact]
    public void A_failing_observer_does_not_change_the_speech_path()
    {
        var path = new SpeechPathState((_, _) => throw new InvalidOperationException("log failed"));

        path.Close(1722);
        Assert.True(path.IsClosed(out _));
        path.ConfirmCancellation(path.ObserveFailures());

        Assert.False(path.IsClosed(out _));
    }
}
