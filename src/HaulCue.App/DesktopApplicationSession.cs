namespace HaulCue.App;

internal static class DesktopApplicationSession
{
    public static void Run(Func<SingleInstanceLease, bool> run, Action launchReplacement, string? instanceName = null)
    {
        bool restart;
        using (var instance = SingleInstanceLease.TryAcquire(instanceName))
        {
            if (instance is null)
            {
                // The user just started HaulCue again: let the running instance show its window.
                AllowSetForegroundWindow(-1);
                return;
            }
            // The real app scope must unwind successfully, including hotkeys, timers and speech.
            restart = run(instance);
        }
        if (restart) launchReplacement();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
