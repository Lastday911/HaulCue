using HaulCue.Core;

namespace HaulCue.App.Tests;

// Passes every call through and counts the finished ones, so a test can wait
// until the command reader has handled the keys it sent.
internal sealed class CountingOutput(IAnnouncementOutput inner) : IAnnouncementOutput
{
    private int completed;

    public int Completed => Volatile.Read(ref completed);

    public async ValueTask AnnounceAsync(Announcement announcement, CancellationToken cancellationToken = default)
    {
        try { await inner.AnnounceAsync(announcement, cancellationToken); }
        finally { Interlocked.Increment(ref completed); }
    }

    public async ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        try { await inner.StopAsync(cancellationToken); }
        finally { Interlocked.Increment(ref completed); }
    }
}
