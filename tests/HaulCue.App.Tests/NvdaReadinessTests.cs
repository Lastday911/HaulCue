namespace HaulCue.App.Tests;

public sealed class NvdaReadinessTests
{
    [Fact]
    public void Readiness_requires_the_selected_process_event_to_be_signalled()
    {
        var processId = Environment.ProcessId;
        var name = $"Local\\HaulCue.NvdaReady.v1.{processId}";
        Assert.False(WindowsNvdaReadiness.IsReady(processId));
        using (var signal = new EventWaitHandle(false, EventResetMode.ManualReset, name))
        {
            Assert.False(WindowsNvdaReadiness.IsReady(processId));
            signal.Set();
            Assert.True(WindowsNvdaReadiness.IsReady(processId));
            Assert.False(WindowsNvdaReadiness.IsReady(int.MaxValue));
            signal.Reset();
            Assert.False(WindowsNvdaReadiness.IsReady(processId));
        }
        Assert.False(WindowsNvdaReadiness.IsReady(processId));
    }
}
