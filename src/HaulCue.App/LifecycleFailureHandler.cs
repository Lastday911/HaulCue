using System.Text.Json;
using System.Diagnostics;
using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App;

internal interface ILifecycleFailureInteraction
{
    bool IsEts2Foreground { get; }
    void ShowLifecycleError(string message, OutputLanguage language);
}

internal sealed class LifecycleFailureHandler(ApplicationStorage? storage, IOutputGuard guard, ILifecycleFailureInteraction interaction)
{
    private string? Pending => storage is null ? null : Path.Combine(storage.Root, "pending-lifecycle-error.json");
    private enum Presentation { NotShown, Showing, Shown }
    private readonly object reportGate = new();
    private Exception? recordedCause;
    private Presentation presentation;
    private sealed record CallSite(string Module, int MethodToken, int IlOffset);
    private sealed record ErrorRecord(DateTimeOffset Time, string ExceptionType, int HResult, string Build, CallSite[] CallSites, int? NativeErrorCode);

    public void Report(Exception error, OutputLanguage language, bool allowDialog = true)
    {
        // Shutdown rethrows the failed task's exception after the supervisor has
        // already reported it, sometimes as the wrapper of the cause reported first.
        // Each step is marked done only after it happened: a failure is recorded
        // once and its dialog shown once, but a dialog that was not allowed, failed
        // or never reached is offered again by the repeated report.
        var cause = RootCause(error);
        bool recorded;
        lock (reportGate) recorded = ReferenceEquals(recordedCause, cause);
        if (!recorded)
        {
            Record(error);
            lock (reportGate)
            {
                recordedCause = cause;
                presentation = Presentation.NotShown;
            }
        }

        if (!allowDialog) return;
        lock (reportGate)
        {
            // The dialog pumps messages; a report arriving meanwhile must not stack another.
            if (!ReferenceEquals(recordedCause, cause) || presentation != Presentation.NotShown) return;
            presentation = Presentation.Showing;
        }

        var shown = false;
        try
        {
            shown = Present(language);
        }
        finally
        {
            lock (reportGate)
            {
                if (ReferenceEquals(recordedCause, cause))
                    presentation = shown ? Presentation.Shown : Presentation.NotShown;
            }
        }
    }

    private void Record(Exception error)
    {
        // Numeric metadata tokens are resolved against this exact build offline.
        // No exception messages, file paths, method arguments or telemetry are recorded.
        // Every Win32Exception has the same HResult; only the numeric Windows code tells them apart.
        var record = new ErrorRecord(DateTimeOffset.UtcNow, error.GetType().Name, error.HResult, BuildIdentity.Version, CaptureCallSites(error),
            (error as System.ComponentModel.Win32Exception)?.NativeErrorCode);
        try
        {
            if (storage is not null)
            {
                Directory.CreateDirectory(storage.Crashes);
                var json = JsonSerializer.Serialize(record);
                File.WriteAllText(Path.Combine(storage.Crashes, "last-error.json"), json);
                File.WriteAllText(Pending!, json);
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
    }

    public void PresentPending(OutputLanguage language)
    {
        if (File.Exists(Pending)) Present(language);
    }

    // AggregateException.GetBaseException stops at the first non-aggregate
    // exception, so one call does not reach the cause of a wrapped failure.
    private static Exception RootCause(Exception error)
    {
        while (true)
        {
            var inner = error.GetBaseException();
            if (ReferenceEquals(inner, error)) return error;
            error = inner;
        }
    }

    private static CallSite[] CaptureCallSites(Exception error)
    {
        try
        {
            var trace = new StackTrace(error, fNeedFileInfo: false);
            List<CallSite> sites = [];
            for (var index = 0; index < Math.Min(trace.FrameCount, 256) && sites.Count < 16; index++)
            {
                var frame = trace.GetFrame(index);
                var method = frame?.GetMethod();
                var assembly = method?.Module.Assembly;
                var module = assembly == typeof(LifecycleFailureHandler).Assembly ? "App"
                    : assembly == typeof(CommandHandler).Assembly ? "Core"
                    : assembly == typeof(ProtocolTelemetryFeed).Assembly ? "Telemetry" : null;
                if (module is not null && method is not null && frame is not null)
                    sites.Add(new CallSite(module, method.MetadataToken, frame.GetILOffset()));
            }
            return [.. sites];
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // Diagnostics must never replace the original failure.
            return [];
        }
    }

    private bool Present(OutputLanguage language)
    {
        if (!guard.IsOutputAllowed || interaction.IsEts2Foreground) return false;
        var reportLocation = storage?.Crashes ?? (language == OutputLanguage.English ? "storage unavailable" : "Speicherort nicht verfügbar");
        var message = language == OutputLanguage.English
            ? $"HaulCue could not complete an operation. Check the configuration and folder permissions. Local error report (if writable): {reportLocation}. No automatic restart."
            : $"HaulCue konnte einen Vorgang nicht abschließen. Prüfen Sie Konfiguration und Ordnerrechte. Lokaler Fehlerbericht (falls beschreibbar): {reportLocation}. Kein automatischer Neustart.";
        try { interaction.ShowLifecycleError(message, language); }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
        try { if (Pending is { } pending) File.Delete(pending); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        return true;
    }
}
