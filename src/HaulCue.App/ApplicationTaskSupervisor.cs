namespace HaulCue.App;

internal sealed class ApplicationTaskScope(Func<Task> task, Action stopInput) : IDisposable
{
    public ApplicationTaskScope(Task task, Action stopInput) : this(() => task, stopInput) { }
    public void Dispose()
    {
        stopInput();
        try { task().GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
    }
}

internal sealed class ApplicationTaskSupervisor
{
    private readonly Task applicationTask;
    private readonly Action stopInput;
    private readonly Action<Exception> handleFailure;
    private readonly Action exitMessageLoop;
    private int completionObserved;

    public ApplicationTaskSupervisor(
        Task applicationTask,
        Action stopInput,
        Action<Exception> handleFailure,
        Action exitMessageLoop)
    {
        ArgumentNullException.ThrowIfNull(applicationTask);
        ArgumentNullException.ThrowIfNull(stopInput);
        ArgumentNullException.ThrowIfNull(handleFailure);
        ArgumentNullException.ThrowIfNull(exitMessageLoop);
        this.applicationTask = applicationTask;
        this.stopInput = stopInput;
        this.handleFailure = handleFailure;
        this.exitMessageLoop = exitMessageLoop;
    }

    public bool CompletionObserved => Volatile.Read(ref completionObserved) != 0;

    public bool Poll()
    {
        if (!applicationTask.IsCompleted
            || Interlocked.Exchange(ref completionObserved, 1) != 0)
        {
            return false;
        }

        stopInput();
        Exception? failure = null;
        try
        {
            applicationTask.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            failure = exception;
        }

        try
        {
            if (failure is not null)
            {
                handleFailure(failure);
            }
        }
        finally
        {
            exitMessageLoop();
        }

        return true;
    }
}
