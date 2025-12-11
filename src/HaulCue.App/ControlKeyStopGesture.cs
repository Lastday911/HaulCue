namespace HaulCue.App;

internal readonly record struct ControlKeyStroke(bool IsRight, bool IsPressed);

internal sealed class ControlKeyStopGesture(TimeProvider? timeProvider = null)
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private bool leftDown;
    private bool rightDown;
    private int? lastQueryTime;
    private long queryObservedAt;

    public void QueryReceived(int messageTime)
    {
        lastQueryTime = messageTime;
        queryObservedAt = clock.GetTimestamp();
    }

    public bool Observe(ControlKeyStroke stroke, int messageTime)
    {
        var wasDown = stroke.IsRight ? rightDown : leftDown;
        if (stroke.IsRight) rightDown = stroke.IsPressed;
        else leftDown = stroke.IsPressed;

        // WM_HOTKEY is prioritized ahead of older WM_INPUT. Query wins on equal
        // millisecond timestamps too; still consume the key state to reject repeats.
        // Signed 32-bit ordering is ambiguous after half a cycle. A query that old
        // no longer reserves a prefix; monotonic elapsed time does not share that wrap.
        if (lastQueryTime is not null && clock.GetElapsedTime(queryObservedAt).TotalMilliseconds >= int.MaxValue)
            lastQueryTime = null;
        return stroke.IsPressed && !wasDown
            && (lastQueryTime is not { } queryTime || unchecked(messageTime - queryTime) > 0);
    }

    public void Reset()
    {
        leftDown = rightDown = false;
        lastQueryTime = null;
    }
}
