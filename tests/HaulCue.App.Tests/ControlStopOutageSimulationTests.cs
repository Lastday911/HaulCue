using HaulCue.Core;
using HaulCue.Telemetry;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Channels;

namespace HaulCue.App.Tests;

// The reported failure end to end, composed like Program.Run: raw Ctrl input at
// the hotkey window, the command channel, the lifecycle and its supervisor on a
// WinForms timer with a real message loop. Only the native NVDA boundary is
// synthetic, so the user's own NVDA is never touched.
[Collection(DesktopFocusCollection.Name)]
public sealed class ControlStopOutageSimulationTests
{
    private const uint WmInput = 0x00FF;
    private const uint WmHotkey = 0x0312;
    private const int FirstHotkeyId = 0x4843;

    [Fact]
    public void Lone_control_presses_while_nvda_restarts_keep_haulcue_running_and_speech_returns()
    {
        var nvda = new ScriptedNvda { CancelResult = 1722, SpeakResult = 1722 };
        var client = new NvdaControllerClient(nvda, lateCancellationRetryInterval: TimeSpan.FromMilliseconds(200));
        var guard = new AllowOutput();
        using var queue = new AnnouncementQueue(new WrittenSpeechBackend(client, new MessageHistory(guard)), guard);
        var output = new CountingOutput(queue);
        var application = new ApplicationLifecycle(
            new SyntheticTelemetryFeed(new TelemetrySnapshot(TelemetryStatus.Live, 1, 80 / 3.6)),
            output,
            new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            guard);
        var commands = Channel.CreateUnbounded<HotkeyCommand>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
            AllowSynchronousContinuations = false,
        });
        using var cancellation = new CancellationTokenSource();
        var keyboard = new ScriptedControlKey();
        var time = 0;
        var sent = 0;
        using var hotkeys = new GlobalHotkeyWindow(
            HotkeyConfiguration.Defaults,
            command =>
            {
                sent++;
                commands.Writer.TryWrite(command);
            },
            (_, _, _, _) => true,
            (_, _) => true,
            () => 0,
            _ => keyboard,
            () => time);
        var applicationTask = application.RunAsync(
            commands.Reader.ReadAllAsync(cancellation.Token),
            cancellation.Token).AsTask();
        void StopCommandInput()
        {
            commands.Writer.TryComplete();
            cancellation.Cancel();
        }

        Exception? reportedFailure = null;
        var messageLoopExited = false;
        var supervisor = new ApplicationTaskSupervisor(
            applicationTask,
            StopCommandInput,
            failure => reportedFailure = failure,
            () => messageLoopExited = true);
        using var timer = new System.Windows.Forms.Timer { Interval = 10 };
        timer.Tick += (_, _) =>
        {
            if (supervisor.Poll()) timer.Stop();
        };
        timer.Start();

        void TapControl()
        {
            time += 10;
            keyboard.Next = new ControlKeyStroke(false, true);
            SendMessage(hotkeys.Handle, WmInput, 1, 0);
            time += 10;
            keyboard.Next = new ControlKeyStroke(false, false);
            SendMessage(hotkeys.Handle, WmInput, 1, 0);
        }

        void PressQuery(HotkeyCommand command)
        {
            time += 10;
            SendMessage(hotkeys.Handle, WmHotkey, FirstHotkeyId + (int)command, 0);
        }

        void PumpUntilHandled()
        {
            var waited = Stopwatch.StartNew();
            while (output.Completed < sent && !messageLoopExited && waited.ElapsedMilliseconds < 5_000)
            {
                System.Windows.Forms.Application.DoEvents();
                Thread.Sleep(1);
            }

            // Give the supervisor timer a few more ticks to notice a failed lifecycle.
            var settled = Stopwatch.StartNew();
            while (settled.ElapsedMilliseconds < 100 && !messageLoopExited)
            {
                System.Windows.Forms.Application.DoEvents();
                Thread.Sleep(1);
            }
        }

        try
        {
            // NVDA is restarting. The user taps Ctrl as usual, asks for the speed, taps Ctrl again.
            TapControl();
            PumpUntilHandled();
            Assert.Null(reportedFailure);
            Assert.False(messageLoopExited, "The first Ctrl press ended the message loop.");

            TapControl();
            TapControl();
            PressQuery(HotkeyCommand.Speed);
            TapControl();
            PumpUntilHandled();
            Assert.Equal(5, sent);
            Assert.Equal(5, output.Completed);
            Assert.Null(reportedFailure);
            Assert.False(messageLoopExited);
            Assert.False(applicationTask.IsCompleted);
            Assert.Empty(nvda.Spoken);

            // NVDA is back.
            nvda.CancelResult = 0;
            nvda.SpeakResult = 0;
            PressQuery(HotkeyCommand.Navigation);
            PumpUntilHandled();

            var spoken = Assert.Single(nvda.Spoken);
            Assert.StartsWith("Reststrecke", spoken, StringComparison.Ordinal);
            Assert.Null(reportedFailure);
            Assert.False(messageLoopExited);
            Assert.False(applicationTask.IsCompleted);

            // The guard that kept retrying during the outage wakes up after its
            // pause. It must not cancel the answer NVDA is speaking now.
            var cancelsWhenAnswered = nvda.CancelCalls;
            var answering = Stopwatch.StartNew();
            while (answering.ElapsedMilliseconds < 700)
            {
                System.Windows.Forms.Application.DoEvents();
                Thread.Sleep(1);
            }

            Assert.Equal(cancelsWhenAnswered, nvda.CancelCalls);
            Assert.Null(reportedFailure);
        }
        finally
        {
            timer.Stop();
            StopCommandInput();
            var stopping = Stopwatch.StartNew();
            while (!applicationTask.IsCompleted && stopping.ElapsedMilliseconds < 5_000)
            {
                System.Windows.Forms.Application.DoEvents();
                Thread.Sleep(1);
            }

            // Observed so a failed lifecycle does not surface as an unobserved task.
            _ = applicationTask.Exception;
        }
    }

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    private sealed class ScriptedControlKey : IControlKeyInput
    {
        public ControlKeyStroke Next { get; set; }

        public bool TryRead(nint input, out ControlKeyStroke stroke)
        {
            stroke = Next;
            return true;
        }

        public void Dispose()
        {
        }
    }

    private sealed class AllowOutput : IOutputGuard
    {
        public bool IsOutputAllowed => true;
    }
}
