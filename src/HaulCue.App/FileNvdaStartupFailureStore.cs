using System.Text.Json;

namespace HaulCue.App;

internal sealed class FileNvdaStartupFailureStore : INvdaStartupFailureStore
{
    private const string PendingFileName = "pending-nvda-startup-failure.json";
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };
    private readonly string directory;
    private readonly string pendingPath;

    public FileNvdaStartupFailureStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        this.directory = directory;
        pendingPath = Path.Combine(directory, PendingFileName);
    }

    public static FileNvdaStartupFailureStore CreateDefault(string? applicationDirectory = null)
    {
        return new FileNvdaStartupFailureStore(
            ApplicationDataDirectory.Resolve(applicationDirectory));
    }

    public void Save(NvdaStartupFailureRecord failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        Directory.CreateDirectory(directory);
        var temporaryPath = pendingPath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(failure, SerializerOptions));
        File.Move(temporaryPath, pendingPath, overwrite: true);
    }

    public NvdaStartupFailureRecord? LoadPending()
    {
        return File.Exists(pendingPath)
            ? JsonSerializer.Deserialize<NvdaStartupFailureRecord>(File.ReadAllText(pendingPath))
            : null;
    }

    public void ClearPending()
    {
        File.Delete(pendingPath);
    }
}
