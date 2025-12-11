using HaulCue.Core;
using HaulCue.Telemetry;
using System.Threading.Channels;
using System.Diagnostics;

namespace HaulCue.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);
        var outputGuard = new WindowsInputDesktopGuard();
        var interaction = new WindowsPluginFailureInteraction(Path.Combine(AppContext.BaseDirectory, "docs"));
        var failures = new LifecycleFailureHandler(null, outputGuard, interaction);
        var language = OutputLanguageResolver.Resolve(ConfiguredLanguage.Auto);
        UnhandledExceptionEventHandler onUnhandled = (_, e) =>
        {
            if (e.ExceptionObject is Exception error) failures.Report(error, language, allowDialog: false);
        };
        AppDomain.CurrentDomain.UnhandledException += onUnhandled;
        try
        {
            DesktopApplicationSession.Run(instance =>
            {
                var storage = new ApplicationStorage(ApplicationDataDirectory.Resolve());
                failures = new LifecycleFailureHandler(storage, outputGuard, interaction);
                storage.EnsureWritable();
                var configuration = ConfigurationFile.Load(storage.Root);
                language = OutputLanguageResolver.Resolve(configuration.Result.Settings.Language);
                return Run(instance, storage, configuration, outputGuard, interaction, failures);
            }, () =>
            {
                using var replacement = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "HaulCue.exe"))
                {
                    WorkingDirectory = AppContext.BaseDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                }) ?? throw new IOException("HaulCue restart failed.");
            });
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Environment.ExitCode = 1;
            failures.Report(error, language);
        }
        finally { AppDomain.CurrentDomain.UnhandledException -= onUnhandled; }
    }

    private static bool Run(SingleInstanceLease instance, ApplicationStorage storage, LoadedConfiguration configuration,
        WindowsInputDesktopGuard outputGuard, WindowsPluginFailureInteraction interaction, LifecycleFailureHandler failures)
    {
        using var source = new SharedMemoryProtocolFrameSource();
        using var telemetry = new ProtocolTelemetryFeed(source);
        using var processDetector = new Ets2ProcessDetector();
        var directory = storage.Root;
        var settings = configuration.Result.Settings;
        using var log = new TechnicalLog(storage.Logs);
        log.Write(TechnicalEvent.Started);
        using var recorder = new DiagnosticRecorder(storage.Diagnostics, settings.Diagnostics.IncludeNames,
            includePosition: settings.Diagnostics.IncludePosition);
        // NVDA not answering at runtime no longer ends HaulCue; the log keeps the evidence.
        bool speechAvailable = true;
        var speech = new NvdaControllerClient((available, nativeErrorCode) =>
        {
            Volatile.Write(ref speechAvailable, available);
            log.Write(available ? TechnicalEvent.SpeechRestored : TechnicalEvent.SpeechUnavailable, errorCode: nativeErrorCode);
        });
        var startupNotice = new StartupProblemNotice(interaction, interaction);
        var nvdaStartup = new NvdaStartupCoordinator(
            new FileNvdaStartupFailureStore(directory),
            startupNotice,
            outputGuard,
            TimeProvider.System);
        var portableRuntime = new WindowsPortableNvdaRuntime(speech, outputGuard);
        var portableNvda = new PortableNvdaStartup(portableRuntime, TimeProvider.System, AppContext.BaseDirectory);
        var language = OutputLanguageResolver.Resolve(settings.Language);
        var history = new MessageHistory(outputGuard);
        // Do not replace the user's screen reader using a configuration rejected as fatal.
        if (!nvdaStartup.TryEnsureAvailable(speech, settings.Language,
            configuration.Result.IsFatal ? null : () => portableNvda.EnsureRunning(settings.NvdaPortablePath)))
        {
            Environment.ExitCode = 1;
            return OfferRepair(language == OutputLanguage.English
                ? "HaulCue did not start. Check the path to the portable NVDA copy below, then save and start."
                : "HaulCue ist nicht gestartet. Unten den Pfad zur portablen NVDA-Kopie prüfen, dann speichern und starten.",
                SettingsField.NvdaPath);
        }

        failures.PresentPending(OutputLanguageResolver.Resolve(settings.Language));
        using var output = new AnnouncementQueue(new WrittenSpeechBackend(speech, history), outputGuard);
        var failureCoordinator = new PluginFailureCoordinator(
            new FilePluginFailureStore(directory, logDirectory: storage.Logs,
                writeTechnicalLog: log.WriteFailure),
            output,
            outputGuard,
            interaction,
            TimeProvider.System);
        failureCoordinator.PresentPendingAsync().AsTask().GetAwaiter().GetResult();
        var connection = new TelemetryConnectionController(
            telemetry,
            processDetector,
            TimeProvider.System);
        // Read-only local map index from the separate import program.
        // Without it the service announcements stay silent.
        var serviceMap = new ServiceMapStore(
            ServiceMapStore.DefaultFiles(storage.Root), new RunningGameVersion(TimeProvider.System).Get);
        var application = new ApplicationLifecycle(
            telemetry,
            output,
            settings,
            outputGuard,
            ruleEngine: new TelemetryRuleEngine([
                new FuelWarningRule(OutputLanguageResolver.Resolve(settings.Language)),
                new WearWarningRule(OutputLanguageResolver.Resolve(settings.Language))],
                [new ServiceAheadRule(serviceMap, settings.ServiceAnnouncements,
                    OutputLanguageResolver.Resolve(settings.Language), settings.Units)]),
            connectionAnnouncements: new ConnectionAnnouncements(OutputLanguageResolver.Resolve(settings.Language), TimeProvider.System),
            observeDiagnostic: (update, allowed, checkpoint) =>
            {
                log.Observe(update);
                recorder.Observe(update, allowed, checkpoint);
            },
            serviceMap: serviceMap,
            // The "nearest road" query hands a console command to the clipboard.
            copyText: WindowsClipboard.TrySetText);
        var commands = Channel.CreateUnbounded<HotkeyCommand>(
            new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = true,
                AllowSynchronousContinuations = false,
            });
        using var cancellation = new CancellationTokenSource();
        var hotkeyStartup = new HotkeyStartup(
            directory, output, outputGuard, startupNotice, OutputLanguageResolver.Resolve(settings.Language));
        hotkeyStartup.PresentPending();
        startupNotice.StartIsPrevented = configuration.Result.IsFatal;
        GlobalHotkeyWindow? registeredHotkeys = null;
        var startupProblem = configuration.Result.Errors.Count > 0 ? DescribeErrors() : null;
        if (!hotkeyStartup.TryStart(configuration, bindings =>
                {
                    try
                    {
                        registeredHotkeys = new GlobalHotkeyWindow(bindings, command => commands.Writer.TryWrite(command));
                    }
                    catch (HotkeyConfigurationException)
                    {
                        startupNotice.StartIsPrevented = true;
                        throw;
                    }
                },
                _ => nvdaStartup.HandleRuntimeFailure(settings.Language)))
        {
            Environment.ExitCode = 1;
            return OfferRepair(language == OutputLanguage.English
                ? "HaulCue did not start. Correct the setting below, then save and start. The previous file stays as config.json.bak."
                : "HaulCue ist nicht gestartet. Unten die Einstellung korrigieren, dann speichern und starten. Die bisherige Datei bleibt als config.json.bak erhalten.",
                SettingsField.Hotkey);
        }
        using var hotkey = registeredHotkeys!;
        var applicationTask = application.RunAsync(
            commands.Reader.ReadAllAsync(cancellation.Token),
            cancellation.Token).AsTask();
        void StopCommandInput()
        {
            commands.Writer.TryComplete();
            cancellation.Cancel();
        }
        using var running = new ApplicationTaskScope(applicationTask, StopCommandInput);

        void HandleApplicationFailure(Exception exception)
        {
            Environment.ExitCode = 1;
            log.Write(TechnicalEvent.ApplicationFailure, errorCode: exception.HResult);
            failures.Report(exception, OutputLanguageResolver.Resolve(settings.Language));
        }

        bool restartRequested = false;
        Task trayAction = Task.CompletedTask;
        using var trayTaskScope = new ApplicationTaskScope(() => trayAction, StopCommandInput);
        Task mapImportTask = Task.CompletedTask;
        using var mapImportScope = new ApplicationTaskScope(() => mapImportTask, StopCommandInput);
        var indexInUse = ServiceMapStore.DefaultFiles(storage.Root)[0];
        var mapImport = new MapImport(settings.MapImportPath, AppContext.BaseDirectory,
            // An index next to portable data wins at startup, so a new import has to replace that one.
            File.Exists(indexInUse) ? Path.GetDirectoryName(indexInUse) : null);
        MainWindow window = null!; // Assigned before the message loop can run any command.
        using var openedWindow = window = new MainWindow(language, outputGuard, new MainWindowActions
        {
            State = () => new(telemetry.Current.Status, Volatile.Read(ref speechAvailable), serviceMap.State,
                !mapImportTask.IsCompleted, recorder.IsRecording),
            Queries = command => commands.Writer.TryWrite(command),
            Commands = RunCommand,
            History = history,
            Settings = CreateSettingsStore(settings.Hotkeys.Select(x => x.Chord)),
            Language = language,
        }, settings, configuration.Result.Errors.Count == 0 ? null : (language == OutputLanguage.English
            ? "The configuration file contains errors. Saving replaces it; the previous file stays as config.json.bak.\n"
            : "Die Konfigurationsdatei enthält Fehler. Speichern ersetzt sie; die bisherige Datei bleibt als config.json.bak erhalten.\n")
            + DescribeErrors());
        using var tray = new ApplicationTray(language, outputGuard, RunCommand,
            () => telemetry.Current.Status, () => recorder.IsRecording);

        void RunCommand(TrayCommand command)
        {
            try
            {
                switch (command)
                {
                    case TrayCommand.ConnectionStatus:
                        if (trayAction.IsCompleted) trayAction = SpeakTray(ApplicationTray.StatusText(language, telemetry.Current.Status));
                        break;
                    case TrayCommand.TestNvda:
                        if (trayAction.IsCompleted) trayAction = TestNvdaAsync();
                        else ShowMessages(language == OutputLanguage.English
                            ? "A previous tray action is still running. Please try the NVDA test again shortly."
                            : "Eine vorherige Tray-Aktion läuft noch. Bitte den NVDA-Test gleich erneut wählen.");
                        break;
                    case TrayCommand.ShowMessages:
                        ShowMessages();
                        break;
                    case TrayCommand.OpenWindow:
                        window.Open();
                        break;
                    case TrayCommand.OpenSettings:
                        window.Open(WindowPage.Settings);
                        break;
                    case TrayCommand.OpenRecordings:
                        OpenPath(storage.Diagnostics);
                        break;
                    case TrayCommand.ImportMap:
                        // Also covers the spoken "started" message before the program runs.
                        if (!mapImportTask.IsCompleted) break;
                        if (mapImport.IsAvailable) mapImportTask = ImportMapAsync();
                        else
                        {
                            MessageBox.Show(language == OutputLanguage.English
                                ? "The map import program was not found. Choose it in the settings, then save and restart."
                                : "Das Kartenimportprogramm wurde nicht gefunden. In den Einstellungen auswählen, dann speichern und neu starten.",
                                "HaulCue", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            window.OpenMapImportSetting();
                        }
                        break;
                    case TrayCommand.ToggleRecording:
                        if (trayAction.IsCompleted) trayAction = ToggleRecordingAsync();
                        break;
                    case TrayCommand.About:
                        MessageBox.Show("HaulCue " + BuildIdentity.Version + (language == OutputLanguage.English
                            ? "\nLocal ETS2 telemetry information. NVDA only. Unsigned pre-release build. No automatic uploads."
                            : "\nLokale ETS2-Telemetrieinformationen. Ausschließlich NVDA. Unsignierte Vorabversion. Keine automatischen Uploads."),
                            "HaulCue", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        break;
                    case TrayCommand.Restart:
                        restartRequested = true;
                        StopCommandInput();
                        Application.ExitThread();
                        break;
                    case TrayCommand.Exit:
                        StopCommandInput();
                        Application.ExitThread();
                        break;
                    case TrayCommand.OpenConfiguration:
                        var reminder = OutputLanguageResolver.Resolve(settings.Language) == OutputLanguage.English
                            ? "Configuration changes apply after restarting HaulCue."
                            : "Konfigurationsänderungen gelten nach einem HaulCue-Neustart.";
                        // The user requested this dialog and may intentionally move focus away from ETS2.
                        System.Windows.Forms.MessageBox.Show(reminder, "HaulCue", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        if (outputGuard.IsOutputAllowed) OpenPath(storage.Configuration);
                        break;
                    case TrayCommand.OpenLogs:
                        OpenPath(storage.Logs);
                        break;
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                failures.Report(error, OutputLanguageResolver.Resolve(settings.Language));
            }
        }

        async Task ImportMapAsync()
        {
            try
            {
                await SpeakTray(language == OutputLanguage.English
                    ? "Map import started. This takes about a minute."
                    : "Kartenimport gestartet. Das dauert etwa eine Minute.").ConfigureAwait(false);
                var result = await mapImport.RunAsync(cancellation.Token).ConfigureAwait(false);
                await SpeakTray(MapImport.Describe(result, language)).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        }

        Task SpeakTray(string text) => output.AnnounceAsync(new Announcement(MessagePriority.Manual, text), cancellation.Token).AsTask();

        void ShowMessages(string? text = null)
        {
            if (!outputGuard.IsOutputAllowed) return;
            window.ShowMessages(text ?? history.Read()); // Explicit tray or button action only.
        }

        async Task TestNvdaAsync()
        {
            var text = language == OutputLanguage.English ? "HaulCue NVDA speech test." : "HaulCue NVDA-Sprachtest.";
            ShowMessages(text + Environment.NewLine + (language == OutputLanguage.English
                ? "Please check whether you hear this test sentence. Connection errors appear here. This text is also available without speech."
                : "Bitte prüfe, ob du diesen Testsatz hörst. Verbindungsfehler erscheinen hier. Dieser Text ist auch ohne Sprachausgabe lesbar."));
            try
            {
                // Let the menu/focus events settle before NVDA receives the test.
                await Task.Delay(500, cancellation.Token).ConfigureAwait(false);
                if (!outputGuard.IsOutputAllowed || !window.Visible) return;
                // The speech backend already bounds native calls; do not add an unbounded availability RPC here.
                // Unlike every other message, the test must show that NVDA did not take it.
                await output.AnnounceAsync(new Announcement(MessagePriority.Manual, text), reportUnavailable: true, cancellation.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                var failureText = language == OutputLanguage.English
                    ? "NVDA could not receive the speech test. Please check NVDA. HaulCue speaks again as soon as NVDA answers. Error code: "
                    : "NVDA konnte den Sprachtest nicht empfangen. Bitte NVDA prüfen. HaulCue spricht wieder, sobald NVDA antwortet. Fehlercode: ";
                var errorCode = error is SpeechUnavailableException unavailable ? unavailable.NativeErrorCode : error.HResult;
                failureText += errorCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
                history.Add(failureText);
                try
                {
                    window.BeginInvoke(() =>
                    {
                        if (!window.IsDisposed && outputGuard.IsOutputAllowed) window.ReplaceMessageText(failureText);
                    });
                }
                catch (InvalidOperationException) { /* HaulCue ended during the test. */ }
            }
        }

        async Task ToggleRecordingAsync()
        {
            string text;
            if (recorder.IsRecording)
            {
                await recorder.StopAsync().ConfigureAwait(false);
                log.Write(TechnicalEvent.RecordingStopped);
                text = language == OutputLanguage.English ? "Diagnostic recording stopped." : "Diagnoseaufzeichnung beendet.";
            }
            else if (recorder.Start())
            {
                log.Write(TechnicalEvent.RecordingStarted);
                text = language == OutputLanguage.English ? "Local diagnostic recording started." : "Lokale Diagnoseaufzeichnung gestartet.";
            }
            else text = language == OutputLanguage.English ? "Previous recording is still closing." : "Die vorherige Aufzeichnung wird noch geschlossen.";
            await SpeakTray(text).ConfigureAwait(false);
        }

        static void OpenPath(string path)
        {
            using var opened = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        var applicationSupervisor = new ApplicationTaskSupervisor(
            applicationTask,
            StopCommandInput,
            HandleApplicationFailure,
            Application.ExitThread);
        using var pollTimer = new System.Windows.Forms.Timer
        {
            Interval = (int)TelemetryConnectionController.DisconnectedPollInterval.TotalMilliseconds,
        };
        pollTimer.Tick += (_, _) => ApplyConnectionTick(
            connection.Tick(),
            pollTimer,
            failureCoordinator,
            settings.Language);
        using var applicationTimer = new System.Windows.Forms.Timer
        {
            Interval = 50,
        };
        Task duplicateNotice = Task.CompletedTask;
        TelemetryStatus? loggedStatus = null;
        string? reportedRecordingStop = null;
        bool reportedLogFailure = false;
        applicationTimer.Tick += (_, _) =>
        {
            if (!outputGuard.IsOutputAllowed) _ = history.Read();
            if (loggedStatus != telemetry.Current.Status)
            {
                loggedStatus = telemetry.Current.Status;
                log.Write(TechnicalEvent.Connection, loggedStatus);
            }
            if (recorder.IsRecording) reportedRecordingStop = null;
            if (trayAction.IsFaulted || mapImportTask.IsFaulted)
            {
                // The error dialog pumps messages; a running timer would re-enter here.
                applicationTimer.Stop();
                HandleApplicationFailure((trayAction.Exception ?? mapImportTask.Exception)!.GetBaseException());
                StopCommandInput();
                Application.ExitThread();
                return;
            }
            var reason = recorder.LastStopReason;
            if (outputGuard.IsOutputAllowed && trayAction.IsCompleted && reason is not null and not "manual" and not "shutdown" && reason != reportedRecordingStop)
            {
                reportedRecordingStop = reason;
                log.Write(TechnicalEvent.RecordingStopped);
                trayAction = SpeakTray(language == OutputLanguage.English
                    ? "Diagnostic recording ended automatically. Limit reached or recording error; see the diagnostic folder."
                    : "Diagnoseaufzeichnung automatisch beendet. Grenze erreicht oder Aufzeichnungsfehler; siehe Diagnoseordner.");
            }
            if (outputGuard.IsOutputAllowed && trayAction.IsCompleted && log.HasFailed && !reportedLogFailure)
            {
                reportedLogFailure = true;
                trayAction = SpeakTray(language == OutputLanguage.English ? "Technical logging is unavailable." : "Technisches Protokollieren ist nicht verfügbar.");
            }
            if (!outputGuard.IsOutputAllowed) hotkey.ResetControlGesture();
            if (duplicateNotice.IsFaulted)
            {
                applicationTimer.Stop();
                HandleApplicationFailure(duplicateNotice.Exception!.GetBaseException());
                StopCommandInput();
                Application.ExitThread();
                return;
            }
            if (instance.ConsumeDuplicateNotice() && outputGuard.IsOutputAllowed && duplicateNotice.IsCompleted)
            {
                var text = OutputLanguageResolver.Resolve(settings.Language) == OutputLanguage.English
                    ? "HaulCue is already running." : "HaulCue läuft bereits.";
                duplicateNotice = output.AnnounceAsync(new Announcement(MessagePriority.Manual, text)).AsTask();
                if (!interaction.IsEts2Foreground) window.Open();
            }
            if (applicationSupervisor.Poll())
            {
                applicationTimer.Stop();
            }
        };
        var initialConnection = connection.Tick();
        ApplyConnectionTick(
            initialConnection,
            pollTimer,
            failureCoordinator,
            settings.Language);
        if (!initialConnection.ShouldExit)
        {
            pollTimer.Start();
            applicationTimer.Start();
            // Starting HaulCue is a request to see it, but a running drive keeps the focus.
            if (settings.OpenWindowAtStart && !interaction.IsEts2Foreground) window.Open();
            Application.Run();
        }
        applicationTimer.Stop();
        StopCommandInput();

        if (!applicationSupervisor.CompletionObserved)
        {
            try
            {
                applicationTask.GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                HandleApplicationFailure(exception);
            }
        }
        log.Write(TechnicalEvent.Stopped);
        return restartRequested && Environment.ExitCode == 0;

        string DescribeErrors() => string.Join('\n', configuration.Result.Errors.Select(x => $"{x.Field}: {x.Describe(language)}"));

        SettingsStore CreateSettingsStore(IEnumerable<HotkeyChord> ownChords) => new(storage.Configuration, language, ownChords,
            GlobalHotkeyWindow.IsFree, path =>
            {
                try { return portableRuntime.IsPortableCopyPresent(PortableNvdaStartup.ResolvePath(path, AppContext.BaseDirectory)); }
                catch (PortableNvdaStartupException) { return false; }
            });

        // A wrong setting must be repairable without editing the file by hand. The
        // window also gives the reason for the failed start; it never opens over ETS2.
        bool OfferRepair(string advice, SettingsField field)
        {
            if (!outputGuard.IsOutputAllowed || interaction.IsEts2Foreground) return false;
            var start = false;
            MainWindow? repair = null;
            repair = new MainWindow(language, outputGuard, new MainWindowActions
            {
                State = () => new(TelemetryStatus.Disconnected, false, ServiceMapState.Loading),
                Queries = _ => { },
                Commands = command =>
                {
                    if (command != TrayCommand.Restart) return;
                    start = true;
                    repair!.Close();
                },
                History = history,
                Settings = CreateSettingsStore([]),
                Language = language,
            }, settings, repairNotice: string.Join(Environment.NewLine, advice, startupNotice.Message).TrimEnd());
            using (repair)
            {
                repair.Shown += (_, _) => { repair.Activate(); repair.FocusSetting(field); repair.AnnounceNotice(); };
                Application.Run(repair);
            }
            if (start) Environment.ExitCode = 0;
            return start;
        }
    }

    private static void ApplyConnectionTick(
        ConnectionTickResult result,
        System.Windows.Forms.Timer pollTimer,
        PluginFailureCoordinator failureCoordinator,
        ConfiguredLanguage language)
    {
        pollTimer.Interval = checked((int)result.NextPollDelay.TotalMilliseconds);
        if (result.ShouldExit)
        {
            pollTimer.Stop();
            if (result.Failure is not null)
            {
                failureCoordinator.HandleAsync(result.Failure, language)
                    .AsTask()
                    .GetAwaiter()
                    .GetResult();
            }

            Application.ExitThread();
        }
    }
}
