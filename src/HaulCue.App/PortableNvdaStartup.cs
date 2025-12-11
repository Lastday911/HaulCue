namespace HaulCue.App;

internal enum NvdaProcessState { None, Portable, Other, Unknown, PortableStarting }
internal enum PortableNvdaFailure { MissingCopy, InvalidPath, StartFailed, Timeout, UnsafeDesktop, InspectionFailed }
internal sealed class PortableNvdaStartupException(PortableNvdaFailure failure, string path) : Exception
{
    public PortableNvdaFailure Failure { get; } = failure;
    public string PortablePath { get; } = path;
}

internal interface IPortableNvdaRuntime
{
    IDisposable AcquireStartupLock();
    bool IsDesktopSafe { get; }
    bool IsPortableCopyPresent(string executable);
    NvdaProcessState Inspect(string executable);
    bool IsControllerReady();
    void Start(string executable);
    void Wait(TimeSpan interval);
}

internal sealed class PortableNvdaStartup(IPortableNvdaRuntime runtime, TimeProvider time, string applicationDirectory)
{
    public void EnsureRunning(string configuredPath)
    {
        var path = ResolvePath(configuredPath);
        try
        {
            using var lease = runtime.AcquireStartupLock();
            EnsureSafeDesktop(path);
            if (!runtime.IsPortableCopyPresent(path))
                throw new PortableNvdaStartupException(PortableNvdaFailure.MissingCopy, path);
            var state = Inspect(path);
            if (state is NvdaProcessState.None or NvdaProcessState.Other)
            {
                EnsureSafeDesktop(path);
                // Normal NVDA startup replaces the old instance itself. Never kill a screen reader here.
                runtime.Start(path);
            }
            var started = time.GetTimestamp();
            while (true)
            {
                EnsureSafeDesktop(path);
                if (Inspect(path) == NvdaProcessState.Portable && runtime.IsControllerReady()) return;
                if (time.GetElapsedTime(started) >= TimeSpan.FromSeconds(20))
                    throw new PortableNvdaStartupException(PortableNvdaFailure.Timeout, path);
                runtime.Wait(TimeSpan.FromMilliseconds(250));
            }
        }
        catch (PortableNvdaStartupException) { throw; }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            throw new PortableNvdaStartupException(PortableNvdaFailure.StartFailed, path);
        }
    }

    private NvdaProcessState Inspect(string path)
    {
        var state = runtime.Inspect(path);
        if (state == NvdaProcessState.Unknown)
            throw new PortableNvdaStartupException(PortableNvdaFailure.InspectionFailed, path);
        return state;
    }

    private void EnsureSafeDesktop(string path)
    {
        if (!runtime.IsDesktopSafe)
            throw new PortableNvdaStartupException(PortableNvdaFailure.UnsafeDesktop, path);
    }

    private string ResolvePath(string value) => ResolvePath(value, applicationDirectory);

    public static string ResolvePath(string value, string applicationDirectory)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(value)
                || value.StartsWith('/') || value.StartsWith('\\')
                || (Path.IsPathRooted(value) && !Path.IsPathFullyQualified(value)))
                throw new ArgumentException();
            var path = Path.GetFullPath(value, applicationDirectory);
            if (path.StartsWith('\\') || path.AsSpan(2).Contains(':')
                || !string.Equals(Path.GetFileName(path), "nvda.exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException();
            return path;
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new PortableNvdaStartupException(PortableNvdaFailure.InvalidPath, value);
        }
    }
}
