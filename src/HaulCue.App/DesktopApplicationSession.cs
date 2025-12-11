namespace HaulCue.App;

internal static class DesktopApplicationSession
{
    public static void Run(Func<SingleInstanceLease, bool> run, Action launchReplacement, string? instanceName = null)
    {
        bool restart;
        using (var instance = SingleInstanceLease.TryAcquire(instanceName))
        {
            if (instance is null) return;
            // The real app scope must unwind successfully, including hotkeys, timers and speech.
            restart = run(instance);
        }
        if (restart) launchReplacement();
    }
}
