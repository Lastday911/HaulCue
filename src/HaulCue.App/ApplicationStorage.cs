namespace HaulCue.App;

internal sealed record ApplicationStorage(string Root)
{
    public string Configuration => Path.Combine(Root, "config.json");
    public string Logs => Path.Combine(Root, "logs");
    public string Crashes => Path.Combine(Root, "crashes");
    public string Diagnostics => Path.Combine(Root, "diagnostics");

    public static ApplicationStorage Prepare(string? applicationDirectory = null, string? localDataDirectory = null)
    {
        var storage = new ApplicationStorage(ApplicationDataDirectory.Resolve(applicationDirectory, localDataDirectory));
        storage.EnsureWritable();
        return storage;
    }

    public void EnsureWritable()
    {
        foreach (var directory in new[] { Root, Logs, Crashes, Diagnostics })
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".probe");
            using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                1, FileOptions.DeleteOnClose);
            stream.WriteByte(0);
            stream.Flush(flushToDisk: true);
        }
    }
}
