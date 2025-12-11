namespace HaulCue.App.Tests;

public sealed class ControlKeyStopGestureTests
{
    [Fact]
    public void A_query_older_than_half_a_tick_cycle_does_not_disable_control()
    {
        var clock = new GestureClock();
        var gesture = new ControlKeyStopGesture(clock);
        gesture.QueryReceived(0);
        clock.Milliseconds = (long)int.MaxValue + 100;
        Assert.True(gesture.Observe(new(false, true), unchecked((int)clock.Milliseconds)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Either_control_stops_on_press_not_repeat_or_release(bool right)
    {
        var gesture = new ControlKeyStopGesture();
        Assert.True(gesture.Observe(new(right, true), 10));
        Assert.False(gesture.Observe(new(right, true), 11));
        Assert.False(gesture.Observe(new(right, false), 12));
        Assert.True(gesture.Observe(new(right, true), 13));
    }

    [Fact]
    public void Prioritized_hotkey_cannot_be_cancelled_by_its_older_control_prefix()
    {
        var gesture = new ControlKeyStopGesture();
        gesture.QueryReceived(20);
        Assert.False(gesture.Observe(new(false, true), 10));
        Assert.False(gesture.Observe(new(false, true), 21));
        Assert.False(gesture.Observe(new(false, false), 22));
        Assert.True(gesture.Observe(new(false, true), 23));
    }

    [Fact]
    public void Same_tick_prefix_is_conservatively_ignored_and_tick_wrap_is_supported()
    {
        var gesture = new ControlKeyStopGesture();
        gesture.QueryReceived(int.MaxValue);
        Assert.False(gesture.Observe(new(true, true), int.MaxValue));
        Assert.False(gesture.Observe(new(true, false), int.MinValue));
        Assert.True(gesture.Observe(new(true, true), int.MinValue + 1));
    }

    [Fact]
    public void Reset_after_a_protected_desktop_does_not_leave_a_stuck_control_key()
    {
        var gesture = new ControlKeyStopGesture();
        Assert.True(gesture.Observe(new(false, true), 10));
        gesture.Reset();
        Assert.True(gesture.Observe(new(false, true), 30));
    }

    private sealed class GestureClock : TimeProvider
    {
        public long Milliseconds { get; set; }
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Milliseconds;
    }
}
