using System.Diagnostics;
using HaulCue.Core;

namespace HaulCue.App;

internal enum MapImportResult { Succeeded, GameNotFound, Failed, CouldNotStart }

/// <summary>
/// Starts the separate map import program after an explicit click.
/// HaulCue only launches it as its own process; it neither contains nor loads it.
/// </summary>
internal sealed class MapImport(string configuredPath, string applicationDirectory, string? outputDirectory = null)
{
    private int running;

    public string? Executable { get; } = Resolve(configuredPath, applicationDirectory);

    public bool IsAvailable => Executable is { } file && File.Exists(file);

    public bool IsRunning => Volatile.Read(ref running) != 0;

    public async Task<MapImportResult> RunAsync(CancellationToken cancellationToken)
    {
        if (!IsAvailable || Interlocked.Exchange(ref running, 1) != 0) return MapImportResult.CouldNotStart;
        try
        {
            // No redirected output: the import must survive HaulCue ending before it.
            var start = new ProcessStartInfo(Executable!) { UseShellExecute = false, CreateNoWindow = true };
            if (outputDirectory is not null)
            {
                start.ArgumentList.Add("--output-dir");
                start.ArgumentList.Add(outputDirectory);
            }
            using var process = Process.Start(start);
            if (process is null) return MapImportResult.CouldNotStart;
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return process.ExitCode switch
            {
                0 => MapImportResult.Succeeded,
                3 => MapImportResult.GameNotFound,
                _ => MapImportResult.Failed,
            };
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException)
        {
            return MapImportResult.CouldNotStart;
        }
        finally { Volatile.Write(ref running, 0); }
    }

    public static string Describe(MapImportResult result, OutputLanguage language)
    {
        var english = language == OutputLanguage.English;
        return result switch
        {
            MapImportResult.Succeeded => english ? "Map import finished. Restart HaulCue to use the new map data."
                : "Kartenimport fertig. HaulCue neu starten, um die neuen Kartendaten zu verwenden.",
            MapImportResult.GameNotFound => english ? "Map import stopped: Euro Truck Simulator 2 was not found through Steam."
                : "Kartenimport abgebrochen: Euro Truck Simulator 2 wurde über Steam nicht gefunden.",
            MapImportResult.CouldNotStart => english ? "The map import program could not be started. Check its path in the settings."
                : "Das Kartenimportprogramm konnte nicht gestartet werden. Den Pfad in den Einstellungen prüfen.",
            _ => english ? "Map import failed. The import program may not support the installed game version yet."
                : "Kartenimport fehlgeschlagen. Das Importprogramm unterstützt die installierte Spielversion möglicherweise noch nicht.",
        };
    }

    private static string? Resolve(string path, string directory)
    {
        try { return Path.GetFullPath(path, directory); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }
}
