using System.Runtime.InteropServices;
using HaulCue.Core;

namespace HaulCue.App.Tests;

public sealed class DesktopApplicationSessionTests
{
    [Fact]
    public void Ui_failure_cancels_and_joins_started_work_before_session_can_end()
    {
        using var cancellation = new CancellationTokenSource();
        var task = Task.Delay(Timeout.InfiniteTimeSpan, cancellation.Token);
        void FailAfterStart()
        {
            using var running = new ApplicationTaskScope(task, cancellation.Cancel);
            throw new InvalidOperationException("simulated UI failure after task start");
        }
        Assert.Throws<InvalidOperationException>(FailAfterStart);
        Assert.True(task.IsCanceled);
    }
    [Fact]
    public void User_restart_releases_real_hotkeys_and_instance_before_exactly_one_replacement()
    {
        var name = @"Local\HaulCue-restart-test-" + Guid.NewGuid().ToString("N");
        var bindings = HotkeyConfiguration.Defaults.Select((b, i) => new HotkeyBinding(b.Command, new(15, (uint)(0x7C + i)))).ToArray();
        int launches = 0;
        DesktopApplicationSession.Run(_ =>
        {
            using var window = CreateWindow(bindings);
            using var second = SingleInstanceLease.TryAcquire(name);
            Assert.Null(second);
            return true;
        }, () =>
        {
            using var next = SingleInstanceLease.TryAcquire(name);
            Assert.NotNull(next);
            using var window = CreateWindow(bindings);
            launches++;
        }, name);
        Assert.Equal(1, launches);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Normal_exit_or_failure_never_automatically_restarts(bool fail)
    {
        var name = @"Local\HaulCue-session-test-" + Guid.NewGuid().ToString("N");
        void Run() => DesktopApplicationSession.Run(_ =>
        {
            if (fail) throw new InvalidOperationException("simulated crash");
            return false;
        }, () => Assert.Fail("No automatic restart"), name);
        if (fail) Assert.Throws<InvalidOperationException>(Run);
        else Run();
        using var next = SingleInstanceLease.TryAcquire(name);
        Assert.NotNull(next);
    }

    private static GlobalHotkeyWindow CreateWindow(HotkeyBinding[] bindings) => new(bindings, _ => { },
        RegisterHotKey, UnregisterHotKey, Marshal.GetLastWin32Error);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
}
