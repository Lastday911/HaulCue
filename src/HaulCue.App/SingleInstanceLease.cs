using System.Security.Principal;

namespace HaulCue.App;

internal sealed class SingleInstanceLease : IDisposable
{
    private readonly Mutex mutex;
    private readonly EventWaitHandle duplicateNotice;
    private bool disposed;

    private SingleInstanceLease(Mutex mutex, EventWaitHandle duplicateNotice)
    {
        this.mutex = mutex;
        this.duplicateNotice = duplicateNotice;
    }

    public static SingleInstanceLease? TryAcquire(string? name = null)
    {
        var scope = new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = name is not null };
        if (name is null)
        {
            using var identity = WindowsIdentity.GetCurrent();
            name = @"Global\HaulCue.Instance.v1." + (identity.User?.Value
                ?? throw new InvalidOperationException("Windows user identity unavailable."));
        }
        // Create the notification first so a simultaneous second launch can always signal it.
        var notice = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".duplicate", scope);
        Mutex? mutex = null;
        try
        {
            mutex = new Mutex(true, name, scope, out var created);
            if (created) return new(mutex, notice);
            notice.Set();
            mutex.Dispose();
            notice.Dispose();
            return null;
        }
        catch { mutex?.Dispose(); notice.Dispose(); throw; }
    }

    public bool ConsumeDuplicateNotice() => duplicateNotice.WaitOne(0);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        mutex.ReleaseMutex();
        mutex.Dispose();
        duplicateNotice.Dispose();
    }
}
