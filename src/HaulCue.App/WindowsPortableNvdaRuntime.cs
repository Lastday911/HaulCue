using System.ComponentModel;
using System.Diagnostics;
using HaulCue.Core;

namespace HaulCue.App;

internal sealed class WindowsPortableNvdaRuntime(ISpeechBackend speech, IOutputGuard desktop) : IPortableNvdaRuntime
{
    private int? readyCandidateProcessId;
    public bool IsDesktopSafe => desktop.IsOutputAllowed;

    public IDisposable AcquireStartupLock() => new StartupLease();

    public bool IsPortableCopyPresent(string executable)
    {
        var directory = Path.GetDirectoryName(executable)!;
        // Require the prepared portable profile and driving-key add-on before replacing desktop NVDA.
        return File.Exists(executable)
            && File.Exists(Path.Combine(directory, "userConfig", "addons", "haulcueDrivingKeys", "manifest.ini"))
            && File.Exists(Path.Combine(directory, "userConfig", "addons", "haulcueDrivingKeys", "appModules", "eurotrucks2.py"))
            && File.Exists(Path.Combine(directory, "userConfig", "addons", "haulcueDrivingKeys", "globalPlugins", "haulcueStartup.py"));
    }

    public NvdaProcessState Inspect(string executable)
    {
        readyCandidateProcessId = null;
        int? candidate = null;
        using var current = Process.GetCurrentProcess();
        var state = NvdaProcessState.None;
        var processes = Process.GetProcessesByName("nvda");
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (process.HasExited || process.SessionId != current.SessionId) continue;
                    var path = WindowsProcessImagePath.Read(process.Id);
                    if (path is null) return NvdaProcessState.Unknown;
                    var found = string.Equals(Path.GetFullPath(path), executable, StringComparison.OrdinalIgnoreCase)
                        ? NvdaProcessState.Portable : NvdaProcessState.Other;
                    if (found == NvdaProcessState.Portable) candidate = process.Id;
                    state = CombineProcessStates(state, found);
                }
                catch (InvalidOperationException) { /* Process exited while inspecting it. */ }
                catch (Win32Exception) { return NvdaProcessState.Unknown; }
            }
            if (state == NvdaProcessState.Portable) readyCandidateProcessId = candidate;
            return state;
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    public bool IsControllerReady()
    {
        if (readyCandidateProcessId is not { } processId || !WindowsNvdaReadiness.IsReady(processId)) return false;
        // A stalled RPC must not strand startup or create repeated abandoned probes.
        try
        {
            Task.Run(speech.EnsureAvailable).WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
            return true;
        }
        catch (Win32Exception) { return false; }
    }

    internal static NvdaProcessState CombineProcessStates(NvdaProcessState previous, NvdaProcessState found)
    {
        if (previous == NvdaProcessState.None) return found;
        // Never restart a target already present during replacement, but do not use the old controller.
        return previous is NvdaProcessState.Portable or NvdaProcessState.PortableStarting || found == NvdaProcessState.Portable
            ? NvdaProcessState.PortableStarting : NvdaProcessState.Other;
    }

    public void Start(string executable)
    {
        using var process = Process.Start(CreateStartInfo(executable))
            ?? throw new InvalidOperationException("NVDA did not start.");
    }

    internal static ProcessStartInfo CreateStartInfo(string executable)
    {
        var directory = Path.GetDirectoryName(executable)!;
        var info = new ProcessStartInfo(executable)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        info.ArgumentList.Add("--minimal");
        info.ArgumentList.Add("--config-path");
        info.ArgumentList.Add(Path.Combine(directory, "userConfig"));
        return info;
    }

    public void Wait(TimeSpan interval) => Thread.Sleep(interval);

    private sealed class StartupLease : IDisposable
    {
        private readonly Mutex mutex = new(false, @"Local\HaulCue.PortableNvdaStartup.v1");
        public StartupLease()
        {
            try
            {
                try
                {
                    if (!mutex.WaitOne(TimeSpan.FromSeconds(25))) throw new TimeoutException();
                }
                catch (AbandonedMutexException) { /* Ownership was acquired after a failed prior startup. */ }
            }
            catch { mutex.Dispose(); throw; }
        }
        public void Dispose() { mutex.ReleaseMutex(); mutex.Dispose(); }
    }
}
