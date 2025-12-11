using HaulCue.Core;

namespace HaulCue.App;

internal sealed record NvdaStartupErrorText(string Title, string Message);

internal sealed record NvdaStartupFailureRecord(
    ConfiguredLanguage Language,
    DateTimeOffset OccurredAt,
    PortableNvdaFailure? PortableFailure = null,
    string? PortablePath = null);

internal interface INvdaStartupInteraction
{
    bool IsEts2Foreground { get; }

    void ShowNvdaUnavailable(NvdaStartupErrorText text);
}

internal interface INvdaStartupFailureStore
{
    void Save(NvdaStartupFailureRecord failure);

    NvdaStartupFailureRecord? LoadPending();

    void ClearPending();
}

internal sealed class NvdaStartupCoordinator
{
    private readonly INvdaStartupFailureStore store;
    private readonly INvdaStartupInteraction interaction;
    private readonly IOutputGuard outputGuard;
    private readonly TimeProvider timeProvider;
    private bool presentedPending;

    public NvdaStartupCoordinator(
        INvdaStartupFailureStore store,
        INvdaStartupInteraction interaction,
        IOutputGuard outputGuard,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(interaction);
        ArgumentNullException.ThrowIfNull(outputGuard);
        ArgumentNullException.ThrowIfNull(timeProvider);
        this.store = store;
        this.interaction = interaction;
        this.outputGuard = outputGuard;
        this.timeProvider = timeProvider;
    }

    public void PresentPending()
    {
        NvdaStartupFailureRecord? pending;
        try
        {
            pending = store.LoadPending();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return;
        }

        if (pending is null
            || interaction.IsEts2Foreground
            || !outputGuard.IsOutputAllowed)
        {
            return;
        }

        interaction.ShowNvdaUnavailable(Format(pending.Language, pending.PortableFailure, pending.PortablePath));
        presentedPending = true;
        TryClearPending();
    }

    public bool TryEnsureAvailable(ISpeechBackend backend, ConfiguredLanguage language, Action? preparePortable = null)
    {
        ArgumentNullException.ThrowIfNull(backend);
        try
        {
            if (preparePortable is not null) preparePortable();
            else backend.EnsureAvailable();
            TryClearPending();
            return true;
        }
        catch (PortableNvdaStartupException error)
        {
            RecordAndPresentFailure(language, error.Failure, error.PortablePath);
            return false;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            RecordAndPresentFailure(language);
            return false;
        }
    }

    public void HandleRuntimeFailure(ConfiguredLanguage language)
    {
        RecordAndPresentFailure(language);
    }

    private void RecordAndPresentFailure(ConfiguredLanguage language, PortableNvdaFailure? portableFailure = null, string? portablePath = null)
    {
        TrySave(new NvdaStartupFailureRecord(language, timeProvider.GetUtcNow(), portableFailure, portablePath));
        if (!interaction.IsEts2Foreground
            && !presentedPending
            && outputGuard.IsOutputAllowed)
        {
            interaction.ShowNvdaUnavailable(Format(language, portableFailure, portablePath));
            TryClearPending();
        }
    }

    private void TrySave(NvdaStartupFailureRecord failure)
    {
        try
        {
            store.Save(failure);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Persistence is best-effort; a safe immediate dialog remains available.
        }
    }

    private void TryClearPending()
    {
        try
        {
            store.ClearPending();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A presented error may remain pending when local cleanup is unavailable.
        }
    }

    private static NvdaStartupErrorText Format(ConfiguredLanguage language, PortableNvdaFailure? portableFailure = null, string? portablePath = null)
    {
        if (portableFailure is { } failure)
        {
            var english = OutputLanguageResolver.Resolve(language) == OutputLanguage.English;
            var reason = failure switch
            {
                PortableNvdaFailure.MissingCopy => english
                    ? "The prepared portable NVDA copy or HaulCue driving-key add-on is missing. Existing NVDA was not replaced."
                    : "Die vorbereitete portable NVDA-Kopie oder die HaulCue-Fahrtastenerweiterung fehlt. Laufendes NVDA wurde nicht ersetzt.",
                PortableNvdaFailure.InvalidPath => english ? "The portable NVDA path is invalid. Use a local path to nvda.exe."
                    : "Der portable NVDA-Pfad ist ungültig. Verwenden Sie einen lokalen Pfad zur nvda.exe.",
                PortableNvdaFailure.Timeout => english ? "Portable NVDA was not ready within 20 seconds. Check that the updated HaulCue add-on is enabled, then restart NVDA and HaulCue."
                    : "Portables NVDA war innerhalb von 20 Sekunden nicht bereit. Prüfen Sie, ob die aktualisierte HaulCue-Erweiterung aktiviert ist, und starten Sie NVDA und HaulCue neu.",
                PortableNvdaFailure.UnsafeDesktop => english ? "Portable NVDA startup was stopped because the Windows desktop is locked or unavailable."
                    : "Der portable NVDA-Start wurde wegen eines gesperrten oder nicht verfügbaren Windows-Desktops abgebrochen.",
                PortableNvdaFailure.InspectionFailed => english ? "The running NVDA instance could not be identified safely. No further replacement was attempted."
                    : "Die laufende NVDA-Instanz konnte nicht sicher erkannt werden. Kein weiterer Wechsel wurde versucht.",
                _ => english ? "Portable NVDA could not be started. Check the prepared copy and access permissions."
                    : "Portables NVDA konnte nicht gestartet werden. Prüfen Sie die vorbereitete Kopie und Zugriffsrechte.",
            };
            return new(english ? "HaulCue cannot start" : "HaulCue kann nicht gestartet werden",
                reason + Environment.NewLine + "nvdaPortablePath: " + portablePath);
        }
        return OutputLanguageResolver.Resolve(language) == OutputLanguage.English
            ? new NvdaStartupErrorText(
                "HaulCue cannot start",
                "NVDA is not available. Start NVDA, then start HaulCue again.")
            : new NvdaStartupErrorText(
                "HaulCue kann nicht gestartet werden",
                "NVDA ist nicht verfügbar. Starten Sie NVDA und anschließend HaulCue erneut.");
    }
}
