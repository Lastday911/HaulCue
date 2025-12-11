namespace HaulCue.App.Tests;

public sealed class PortableNvdaStartupTests
{
    private static readonly string DirectoryPath = Path.Combine(Path.GetTempPath(), "HaulCue test app");
    private static readonly string Executable = Path.Combine(DirectoryPath, "NVDA", "nvda.exe");

    [Fact]
    public void Launch_is_hidden_non_elevated_and_explicitly_uses_the_portable_profile()
    {
        var info = WindowsPortableNvdaRuntime.CreateStartInfo(Executable);
        Assert.Equal(Executable, info.FileName);
        Assert.False(info.UseShellExecute);
        Assert.True(info.CreateNoWindow);
        Assert.Equal(System.Diagnostics.ProcessWindowStyle.Hidden, info.WindowStyle);
        Assert.Empty(info.Verb);
        Assert.Equal(["--minimal", "--config-path", Path.Combine(DirectoryPath, "NVDA", "userConfig")], info.ArgumentList);
    }

    [Fact]
    public void Absolute_path_with_spaces_does_not_depend_on_working_directory()
    {
        var runtime = new Runtime();
        runtime.OnWait = () => { runtime.State = NvdaProcessState.Portable; runtime.Ready = true; };
        new PortableNvdaStartup(runtime, runtime, DirectoryPath).EnsureRunning(Executable);
        Assert.Equal(Executable, runtime.StartedPath);
    }

    [Fact]
    public void Launch_failure_is_localized_by_the_startup_boundary_without_retries()
    {
        var runtime = new Runtime { StartFailure = new System.ComponentModel.Win32Exception(5) };
        Assert.Equal(PortableNvdaFailure.StartFailed, Assert.Throws<PortableNvdaStartupException>(() => Start(runtime)).Failure);
        Assert.Equal(1, runtime.Starts);
        Assert.Equal(0, runtime.Waits);
    }

    [Fact]
    public void Running_portable_is_reused_without_restart()
    {
        var runtime = new Runtime { State = NvdaProcessState.Portable, Ready = true };
        Start(runtime);
        Assert.Equal(0, runtime.Starts);
        Assert.True(runtime.Probes > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Missing_or_desktop_nvda_starts_the_selected_portable_once(bool desktop)
    {
        var runtime = new Runtime { State = desktop ? NvdaProcessState.Other : NvdaProcessState.None };
        runtime.OnWait = () => { runtime.State = NvdaProcessState.Portable; runtime.Ready = true; };
        Start(runtime);
        Assert.Equal(1, runtime.Starts);
        Assert.Equal(Executable, runtime.StartedPath);
    }

    [Fact]
    public void Starting_portable_is_waited_for_not_restarted()
    {
        var runtime = new Runtime { State = NvdaProcessState.Portable };
        runtime.OnWait = () => runtime.Ready = true;
        Start(runtime);
        Assert.Equal(0, runtime.Starts);
        Assert.True(runtime.Waits > 0);
    }

    [Fact]
    public void Overlapping_portable_and_desktop_processes_are_waited_for_not_restarted()
    {
        var runtime = new Runtime { State = NvdaProcessState.PortableStarting, Ready = true };
        runtime.OnWait = () => runtime.State = NvdaProcessState.Portable;
        Start(runtime);
        Assert.Equal(0, runtime.Starts);
        Assert.True(runtime.Waits > 0);
    }

    [Fact]
    public void Process_overlap_is_recognized_regardless_of_enumeration_order()
    {
        Assert.Equal(NvdaProcessState.PortableStarting,
            WindowsPortableNvdaRuntime.CombineProcessStates(NvdaProcessState.Portable, NvdaProcessState.Other));
        Assert.Equal(NvdaProcessState.PortableStarting,
            WindowsPortableNvdaRuntime.CombineProcessStates(NvdaProcessState.Other, NvdaProcessState.Portable));
        Assert.Equal(NvdaProcessState.PortableStarting,
            WindowsPortableNvdaRuntime.CombineProcessStates(NvdaProcessState.PortableStarting, NvdaProcessState.Other));
    }

    [Fact]
    public void Missing_copy_does_not_replace_desktop_nvda()
    {
        var runtime = new Runtime { State = NvdaProcessState.Other, CopyPresent = false, Ready = true };
        Assert.Equal(PortableNvdaFailure.MissingCopy, Assert.Throws<PortableNvdaStartupException>(() => Start(runtime)).Failure);
        Assert.Equal(0, runtime.Starts);
    }

    [Fact]
    public void A_responding_desktop_controller_is_not_portable_readiness()
    {
        var runtime = new Runtime { State = NvdaProcessState.Other, Ready = true };
        Assert.Equal(PortableNvdaFailure.Timeout, Assert.Throws<PortableNvdaStartupException>(() => Start(runtime)).Failure);
        Assert.Equal(1, runtime.Starts);
        Assert.InRange(runtime.Waits, 1, 81);
    }

    [Fact]
    public void Unknown_process_identity_does_not_replace_any_screen_reader()
    {
        var runtime = new Runtime { State = NvdaProcessState.Unknown };
        Assert.Equal(PortableNvdaFailure.InspectionFailed, Assert.Throws<PortableNvdaStartupException>(() => Start(runtime)).Failure);
        Assert.Equal(0, runtime.Starts);
    }

    [Fact]
    public void Locked_desktop_prevents_launch()
    {
        var runtime = new Runtime { IsDesktopSafe = false };
        Assert.Equal(PortableNvdaFailure.UnsafeDesktop, Assert.Throws<PortableNvdaStartupException>(() => Start(runtime)).Failure);
        Assert.Equal(0, runtime.Starts);
    }

    [Fact]
    public void Lock_during_start_stops_waiting_without_another_launch()
    {
        var runtime = new Runtime();
        runtime.OnWait = () => runtime.IsDesktopSafe = false;
        Assert.Equal(PortableNvdaFailure.UnsafeDesktop, Assert.Throws<PortableNvdaStartupException>(() => Start(runtime)).Failure);
        Assert.Equal(1, runtime.Starts);
    }

    [Theory]
    [InlineData("\\\\server\\share\\nvda.exe")]
    [InlineData("https://example.com/nvda.exe")]
    [InlineData("NVDA/other.exe")]
    [InlineData("")]
    [InlineData("C:nvda.exe")]
    public void Unsafe_or_ambiguous_paths_are_rejected(string path)
    {
        var runtime = new Runtime();
        Assert.Equal(PortableNvdaFailure.InvalidPath,
            Assert.Throws<PortableNvdaStartupException>(() => new PortableNvdaStartup(runtime, runtime, DirectoryPath).EnsureRunning(path)).Failure);
        Assert.Equal(0, runtime.Starts);
    }

    private static void Start(Runtime runtime) => new PortableNvdaStartup(runtime, runtime, DirectoryPath).EnsureRunning("NVDA/nvda.exe");

    private sealed class Runtime : TimeProvider, IPortableNvdaRuntime
    {
        private long timestamp;
        public NvdaProcessState State { get; set; }
        public bool Ready { get; set; }
        public bool CopyPresent { get; set; } = true;
        public bool IsDesktopSafe { get; set; } = true;
        public int Starts { get; private set; }
        public int Probes { get; private set; }
        public int Waits { get; private set; }
        public string? StartedPath { get; private set; }
        public Action? OnWait { get; set; }
        public Exception? StartFailure { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        public IDisposable AcquireStartupLock() => new Lease();
        public bool IsPortableCopyPresent(string executable) => CopyPresent;
        public NvdaProcessState Inspect(string executable) { Probes++; return State; }
        public bool IsControllerReady() => Ready;
        public void Start(string executable) { Starts++; StartedPath = executable; if (StartFailure is not null) throw StartFailure; }
        public void Wait(TimeSpan interval) { timestamp += interval.Ticks; Waits++; OnWait?.Invoke(); }
        private sealed class Lease : IDisposable { public void Dispose() { } }
    }
}
