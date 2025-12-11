using System.Text;
using System.Text.Json;
using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App;

public sealed record PluginFailureText(
    string Title,
    string Message,
    string OpenGuideQuestion,
    string OpenGuideButton,
    string CloseButton);

public static class PluginFailureTextFormatter
{
    public static string GuideFileName(ConfiguredLanguage language) =>
        OutputLanguageResolver.Resolve(language) == OutputLanguage.English ? "installation.en.md" : "installation.de.md";

    public static PluginFailureText Format(
        TelemetryConnectionFailure failure,
        ConfiguredLanguage language,
        string? originatingBuild = null)
    {
        ArgumentNullException.ThrowIfNull(failure);
        var useEnglish = OutputLanguageResolver.Resolve(language) == OutputLanguage.English;
        if (failure.Kind is TelemetryConnectionFailureKind.BackendAccess
            or TelemetryConnectionFailureKind.ProcessDetection or TelemetryConnectionFailureKind.WriterFailure)
        {
            var stage = failure.Kind switch
            {
                TelemetryConnectionFailureKind.ProcessDetection => useEnglish ? "ETS2 process detection" : "ETS2-Prozesserkennung",
                TelemetryConnectionFailureKind.WriterFailure => useEnglish ? "plugin writer state" : "Plugin-Schreibzustand",
                _ => useEnglish ? "shared-memory access" : "Shared-Memory-Zugriff",
            };
            var code = failure.ErrorCode is int number ? $"0x{number:X8}" : useEnglish ? "not supplied" : "nicht übermittelt";
            var build = originatingBuild ?? (useEnglish ? "unknown (older error record)" : "unbekannt (älterer Fehlerbericht)");
            var details = useEnglish
                ? $"Telemetry backend error during {stage}. Error code: {code}. Do not run HaulCue or ETS2 as administrator. Please report this code and originating build: {build}."
                : $"Telemetrie-Backend-Fehler bei {stage}. Fehlercode: {code}. HaulCue und ETS2 nicht als Administrator ausführen. Bitte diesen Code und ursprünglichen Build melden: {build}.";
            return new PluginFailureText(
                useEnglish ? "HaulCue: Telemetry backend error" : "HaulCue: Telemetrie-Backend-Fehler",
                details, useEnglish ? "Open the troubleshooting guide?" : "Fehlerbehebung öffnen?",
                useEnglish ? "Open guide" : "Anleitung öffnen", useEnglish ? "Close" : "Schließen");
        }
        var found = failure.Found?.ToString()
            ?? (failure.Kind == TelemetryConnectionFailureKind.MissingPlugin
                ? useEnglish ? "no compatible plugin" : "kein kompatibles Plugin"
                : useEnglish ? "unknown protocol version" : "unbekannte Protokollversion");

        if (useEnglish)
        {
            var message = failure.Kind == TelemetryConnectionFailureKind.UnsupportedEnvironment
                ? $"HaulCue requires telemetry protocol {failure.Expected}. Found: {found}. "
                    + "The plugin reports an unsupported ETS2 or telemetry SDK version."
                : $"HaulCue requires telemetry protocol {failure.Expected}. "
                    + $"Found: {found}. Install the matching HaulCue telemetry plugin.";
            return new PluginFailureText(
                "HaulCue: Telemetry plugin error",
                message,
                "Open the installation guide?",
                "Open guide",
                "Close");
        }

        var germanMessage = failure.Kind == TelemetryConnectionFailureKind.UnsupportedEnvironment
            ? $"HaulCue benötigt das Telemetrieprotokoll {failure.Expected}. Gefunden: {found}. "
                + "Das Plugin meldet eine nicht unterstützte ETS2- oder Telemetrie-SDK-Version."
            : $"HaulCue benötigt das Telemetrieprotokoll {failure.Expected}. "
                + $"Gefunden: {found}. Installieren Sie das passende HaulCue-Telemetrie-Plugin.";
        return new PluginFailureText(
            "HaulCue: Telemetrie-Pluginfehler",
            germanMessage,
            "Installationsanleitung öffnen?",
            "Anleitung öffnen",
            "Schließen");
    }
}

public sealed record PluginFailureRecord(
    TelemetryConnectionFailure Failure,
    ConfiguredLanguage Language,
    DateTimeOffset OccurredAtUtc)
{
    public string? Build { get; init; }
}

public interface IPluginFailureStore
{
    ValueTask SaveAsync(
        PluginFailureRecord failure,
        CancellationToken cancellationToken = default);

    ValueTask<PluginFailureRecord?> LoadPendingAsync(
        CancellationToken cancellationToken = default);

    ValueTask ClearPendingAsync(CancellationToken cancellationToken = default);
}

public interface IPluginFailureInteraction
{
    bool IsEts2Foreground { get; }

    bool ConfirmOpenInstallationGuide(PluginFailureText text);

    void OpenInstallationGuide(ConfiguredLanguage language);
}

public sealed class PluginFailureCoordinator
{
    private readonly IPluginFailureStore store;
    private readonly IAnnouncementOutput output;
    private readonly IOutputGuard outputGuard;
    private readonly IPluginFailureInteraction interaction;
    private readonly TimeProvider timeProvider;

    public PluginFailureCoordinator(
        IPluginFailureStore store,
        IAnnouncementOutput output,
        IOutputGuard outputGuard,
        IPluginFailureInteraction interaction,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(outputGuard);
        ArgumentNullException.ThrowIfNull(interaction);
        ArgumentNullException.ThrowIfNull(timeProvider);
        this.store = store;
        this.output = output;
        this.outputGuard = outputGuard;
        this.interaction = interaction;
        this.timeProvider = timeProvider;
    }

    public async ValueTask HandleAsync(
        TelemetryConnectionFailure failure,
        ConfiguredLanguage language,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(failure);
        cancellationToken.ThrowIfCancellationRequested();
        var record = new PluginFailureRecord(
            failure,
            language,
            timeProvider.GetUtcNow())
        { Build = BuildIdentity.Version };
        try
        {
            await store.SaveAsync(record, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException
            and not OperationCanceledException)
        {
            // Persistence is best-effort; the accessible error path must still run.
        }

        await PresentAsync(record, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask PresentPendingAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PluginFailureRecord? pending;
        try
        {
            pending = await store.LoadPendingAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException
            and not OperationCanceledException)
        {
            return;
        }

        if (pending is not null
            && outputGuard.IsOutputAllowed
            && !interaction.IsEts2Foreground)
        {
            await PresentAsync(pending, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask PresentAsync(
        PluginFailureRecord record,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!outputGuard.IsOutputAllowed)
        {
            return;
        }

        var text = PluginFailureTextFormatter.Format(record.Failure, record.Language, record.Build);
        try
        {
            await output.AnnounceAsync(
                new Announcement(MessagePriority.ConnectionOrJob, text.Message),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException
            and not OperationCanceledException)
        {
            // The safe visual path below remains available when NVDA cannot speak.
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!outputGuard.IsOutputAllowed)
        {
            return;
        }

        var ets2IsForeground = interaction.IsEts2Foreground;
        if (!outputGuard.IsOutputAllowed || ets2IsForeground)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var openGuide = interaction.ConfirmOpenInstallationGuide(text);
        if (openGuide && outputGuard.IsOutputAllowed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            interaction.OpenInstallationGuide(record.Language);
        }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await store.ClearPendingAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException
            and not OperationCanceledException)
        {
            // A presented error may remain pending if local cleanup is unavailable.
        }
    }
}

public sealed class FilePluginFailureStore : IPluginFailureStore
{
    private const string PendingFileName = "pending-plugin-failure.json";
    private const string LogFileName = "plugin-failures.jsonl";
    private const long DefaultMaximumLogBytes = 1_000_000;
    private const int DefaultMaximumLogFiles = 5;
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };
    private readonly string directory;
    private readonly string pendingPath;
    private readonly string logPath;
    private readonly long maximumLogBytes;
    private readonly int maximumLogFiles;
    private readonly Action<PluginFailureRecord>? writeTechnicalLog;

    public FilePluginFailureStore(
        string directory,
        long maximumLogBytes = DefaultMaximumLogBytes,
        int maximumLogFiles = DefaultMaximumLogFiles,
        string? logDirectory = null,
        Action<PluginFailureRecord>? writeTechnicalLog = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLogBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLogFiles);
        this.directory = directory;
        this.maximumLogBytes = maximumLogBytes;
        this.maximumLogFiles = maximumLogFiles;
        this.writeTechnicalLog = writeTechnicalLog;
        pendingPath = Path.Combine(directory, PendingFileName);
        logPath = Path.Combine(logDirectory ?? directory, LogFileName);
    }

    public static FilePluginFailureStore CreateDefault(string? applicationDirectory = null)
    {
        return new FilePluginFailureStore(
            ApplicationDataDirectory.Resolve(applicationDirectory));
    }

    public async ValueTask SaveAsync(
        PluginFailureRecord failure,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(failure);
        Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(failure, SerializerOptions);
        var temporaryPath = pendingPath + ".tmp";
        await File.WriteAllTextAsync(temporaryPath, json, cancellationToken).ConfigureAwait(false);
        File.Move(temporaryPath, pendingPath, overwrite: true);
        if (writeTechnicalLog is not null) { writeTechnicalLog(failure); return; }
        var logEntry = JsonSerializer.Serialize(failure);
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        RotateLogIfNeeded(Encoding.UTF8.GetByteCount(logEntry + Environment.NewLine));
        await File.AppendAllTextAsync(
            logPath,
            logEntry + Environment.NewLine,
            cancellationToken).ConfigureAwait(false);
    }

    private void RotateLogIfNeeded(int nextEntryBytes)
    {
        if (!File.Exists(logPath)
            || new FileInfo(logPath).Length + nextEntryBytes <= maximumLogBytes)
        {
            return;
        }

        if (maximumLogFiles == 1)
        {
            File.Delete(logPath);
            return;
        }

        for (var destinationIndex = maximumLogFiles - 1; destinationIndex >= 1; destinationIndex--)
        {
            var source = GetLogPath(destinationIndex - 1);
            if (File.Exists(source))
            {
                File.Move(source, GetLogPath(destinationIndex), overwrite: true);
            }
        }
    }

    private string GetLogPath(int index)
    {
        return index == 0
            ? logPath
            : Path.Combine(Path.GetDirectoryName(logPath)!, $"plugin-failures.{index}.jsonl");
    }

    public async ValueTask<PluginFailureRecord?> LoadPendingAsync(
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(pendingPath))
        {
            return null;
        }

        await using var stream = File.OpenRead(pendingPath);
        return await JsonSerializer.DeserializeAsync<PluginFailureRecord>(
            stream,
            SerializerOptions,
            cancellationToken).ConfigureAwait(false);
    }

    public ValueTask ClearPendingAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        File.Delete(pendingPath);
        return ValueTask.CompletedTask;
    }
}
