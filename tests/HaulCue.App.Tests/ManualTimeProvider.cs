namespace HaulCue.App.Tests;

internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<ManualTimer> timers = [];
    private long now;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Interlocked.Read(ref now);
    public TaskCompletionSource TimerCreated { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (timers)
        {
            var timer = new ManualTimer(this, callback, state);
            timer.Change(dueTime, period);
            timers.Add(timer);
            TimerCreated.TrySetResult();
            return timer;
        }
    }

    public void Advance(TimeSpan elapsed)
    {
        lock (timers)
        {
            Interlocked.Add(ref now, elapsed.Ticks);
            foreach (var timer in timers.ToArray()) timer.Fire();
        }
    }

    private sealed class ManualTimer(ManualTimeProvider clock, TimerCallback callback, object? state) : ITimer
    {
        private long due = long.MaxValue;
        private TimeSpan period;
        public bool Change(TimeSpan dueTime, TimeSpan newPeriod)
        {
            lock (clock.timers)
            {
                due = dueTime == Timeout.InfiniteTimeSpan ? long.MaxValue : clock.now + dueTime.Ticks;
                period = newPeriod;
                return true;
            }
        }
        public void Fire()
        {
            if (due > clock.now) return;
            due = period == Timeout.InfiniteTimeSpan ? long.MaxValue : clock.now + period.Ticks;
            callback(state);
        }
        public void Dispose() { lock (clock.timers) { due = long.MaxValue; clock.timers.Remove(this); } }
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}
