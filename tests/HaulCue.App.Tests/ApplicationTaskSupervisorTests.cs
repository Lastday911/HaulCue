namespace HaulCue.App.Tests;

public sealed class ApplicationTaskSupervisorTests
{
    [Fact]
    public void Faulted_application_stops_input_reports_failure_and_exits_immediately()
    {
        var expected = new InvalidOperationException("Synthetic lifecycle failure.");
        var inputStops = 0;
        var exits = 0;
        Exception? observed = null;
        var supervisor = new ApplicationTaskSupervisor(
            Task.FromException(expected),
            () => inputStops++,
            exception => observed = exception,
            () => exits++);

        var completed = supervisor.Poll();

        Assert.True(completed);
        Assert.True(supervisor.CompletionObserved);
        Assert.Equal(1, inputStops);
        Assert.Same(expected, observed);
        Assert.Equal(1, exits);
        Assert.False(supervisor.Poll());
    }

    [Fact]
    public void Incomplete_application_leaves_the_ui_and_input_running()
    {
        var application = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var actions = 0;
        var supervisor = new ApplicationTaskSupervisor(
            application.Task,
            () => actions++,
            _ => actions++,
            () => actions++);

        Assert.False(supervisor.Poll());
        Assert.False(supervisor.CompletionObserved);
        Assert.Equal(0, actions);
    }

    [Fact]
    public void Cancelled_application_stops_input_and_exits_without_reporting_a_failure()
    {
        var inputStops = 0;
        var failures = 0;
        var exits = 0;
        var supervisor = new ApplicationTaskSupervisor(
            Task.FromCanceled(new CancellationToken(canceled: true)),
            () => inputStops++,
            _ => failures++,
            () => exits++);

        Assert.True(supervisor.Poll());
        Assert.Equal(1, inputStops);
        Assert.Equal(0, failures);
        Assert.Equal(1, exits);
    }
}
