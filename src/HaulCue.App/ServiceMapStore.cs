using System.Diagnostics;
using HaulCue.Core;

namespace HaulCue.App;

/// <summary>
/// Loads the local map index written by the separate import program
/// once, in the background, and never writes to it. Without a usable index the
/// service announcements stay silent and the query says why.
/// </summary>
internal sealed class ServiceMapStore : IServiceMapSource
{
    public const string FolderName = "map";
    public const string FileName = "map-index.json";

    private readonly Func<string?> runningGameVersion;
    private volatile ServiceMapIndex? loaded;
    private volatile int loadState = (int)ServiceMapState.Loading;

    public ServiceMapStore(
        IEnumerable<string> candidateFiles,
        Func<string?>? runningGameVersion = null,
        Func<string, Stream>? openFile = null)
    {
        ArgumentNullException.ThrowIfNull(candidateFiles);
        var files = candidateFiles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        this.runningGameVersion = runningGameVersion ?? (() => null);
        var open = openFile ?? (path => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16));
        Completion = Task.Run(() => Load(files, open));
    }

    /// <summary>Completes when the one load attempt has finished, whatever its result.</summary>
    public Task Completion { get; }

    public ServiceMapState State
    {
        get
        {
            var state = (ServiceMapState)loadState;
            if (state != ServiceMapState.Ready || loaded is not { } index) return state;
            // An index of another game version may describe roads that moved. An
            // unknown running version is no evidence against the index.
            return runningGameVersion() is { } running
                && !string.Equals(running.Trim(), index.GameVersion, StringComparison.OrdinalIgnoreCase)
                    ? ServiceMapState.Outdated
                    : ServiceMapState.Ready;
        }
    }

    public ServiceMapIndex? Index => State == ServiceMapState.Ready ? loaded : null;

    /// <summary>The index file next to the application data, then the import program's default place.</summary>
    public static IReadOnlyList<string> DefaultFiles(string storageRoot, string? localApplicationData = null)
    {
        List<string> files = [Path.Combine(storageRoot, FolderName, FileName)];
        var local = localApplicationData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(local)) files.Add(Path.Combine(local, "HaulCue", FolderName, FileName));
        return files;
    }

    private void Load(string[] files, Func<string, Stream> open)
    {
        var state = ServiceMapState.Missing;
        foreach (var file in files)
        {
            try
            {
                using var stream = open(file);
                loaded = ServiceMapIndex.Parse(stream);
                state = ServiceMapState.Ready;
                break;
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                // Try the next place.
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException
                or NotSupportedException or System.Security.SecurityException)
            {
                // A damaged file is reported as such rather than hidden behind an older copy elsewhere.
                state = ServiceMapState.Invalid;
                break;
            }
        }

        loadState = (int)state;
    }
}

/// <summary>
/// Reads the version of the running game executable, the same way the import
/// program reads it, at most every few seconds.
/// </summary>
internal sealed class RunningGameVersion(TimeProvider time, Func<string?>? read = null)
{
    private static readonly TimeSpan RetryWhileUnknown = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RefreshWhenKnown = TimeSpan.FromSeconds(60);
    private readonly Func<string?> read = read ?? ReadFromProcess;
    private readonly object gate = new();
    private string? version;
    private long nextRead = long.MinValue;

    public string? Get()
    {
        lock (gate)
        {
            var now = time.GetTimestamp();
            if (now < nextRead) return version;
            try { version = read(); }
            catch (Exception error) when (error is not OutOfMemoryException) { version = null; }
            var wait = version is null ? RetryWhileUnknown : RefreshWhenKnown;
            nextRead = now + (long)(wait.TotalSeconds * time.TimestampFrequency);
            return version;
        }
    }

    private static string? ReadFromProcess()
    {
        var processes = Process.GetProcessesByName("eurotrucks2");
        try
        {
            foreach (var process in processes)
            {
                string path;
                try { path = WindowsProcessImagePath.Read(process.Id); }
                catch (System.ComponentModel.Win32Exception) { continue; }
                var product = FileVersionInfo.GetVersionInfo(path).ProductVersion;
                if (!string.IsNullOrWhiteSpace(product)) return product.Split(' ')[0];
            }

            return null;
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }
}
