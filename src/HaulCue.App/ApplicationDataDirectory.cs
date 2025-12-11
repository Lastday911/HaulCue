namespace HaulCue.App;

internal static class ApplicationDataDirectory
{
    public static string Resolve(string? applicationDirectory = null, string? localDataDirectory = null)
    {
        applicationDirectory = Path.GetFullPath(applicationDirectory ?? AppContext.BaseDirectory);
        if (File.Exists(Path.Combine(applicationDirectory, "portable.flag")))
        {
            return Path.Combine(applicationDirectory, "data");
        }

        var localData = localDataDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localData)) throw new IOException("Windows local application data directory is unavailable.");
        return Path.Combine(localData, "HaulCue");
    }
}
