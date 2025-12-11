using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App.Tests;

// The request end to end, composed like Program.Run: telemetry updates, the rule
// engine with the service rule and the fuel warnings, the lifecycle, the real
// announcement queue and the real NVDA client. Only the native NVDA boundary is
// synthetic, so the user's own NVDA is never touched. The scripted NVDA keeps a
// synchronous speech call open the way NVDA does while it is still speaking.
public sealed class ProtectedGuidanceSimulationTests
{
    private const double East = 0.75;
    private const string Guidance = "<speak>Tankstelle voraus, Einfahrt rechts in etwa 500 Metern.</speak>";

    [Fact]
    public async Task A_critical_fuel_warning_waits_until_the_entry_announcement_has_been_spoken()
    {
        var nvda = new ScriptedNvda { HoldSpeech = true };
        await using var simulation = new Simulation(nvda);
        await simulation.DriveToAnnouncementAsync();
        await nvda.WaitForSpeechCallsAsync(1);

        // The tank drops below every threshold while NVDA still speaks the announcement.
        await simulation.SendAsync(x: 1310, fuelLitres: 4);
        await simulation.SendAsync(x: 1320, fuelLitres: 4);

        Assert.Equal(0, nvda.CancelCalls);
        Assert.Equal(1, nvda.SpeechCallsStarted);
        Assert.Empty(nvda.Spoken);

        nvda.ReleaseSpeech();
        await nvda.WaitForSpeechCallsAsync(4);
        await simulation.WaitForSpokenAsync(4);
        Assert.Equal(
            [
                Guidance,
                "<speak>Kritischer Kraftstoff: höchstens 5 Prozent.</speak>",
                "Kraftstoffwarnung: höchstens 20 Prozent.",
                "Kraftstoffwarnung: höchstens 10 Prozent.",
            ],
            nvda.Spoken);
        Assert.Equal(0, nvda.CancelCalls);
    }

    [Fact]
    public async Task An_explicit_query_cuts_the_entry_announcement_off()
    {
        var nvda = new ScriptedNvda { HoldSpeech = true };
        await using var simulation = new Simulation(nvda);
        await simulation.DriveToAnnouncementAsync();
        await nvda.WaitForSpeechCallsAsync(1);

        simulation.Press(HotkeyCommand.Speed);

        await nvda.WaitForCancelCallsAsync(1);
        // A real NVDA ends the cancelled synchronous call by itself.
        nvda.ReleaseSpeech();
        await nvda.WaitForSpeechCallsAsync(2);
        await simulation.WaitForSpokenAsync(2);
        Assert.StartsWith("90 Kilometer pro Stunde.", nvda.Spoken[^1], StringComparison.Ordinal);
    }

    private sealed class Simulation : IAsyncDisposable
    {
        private readonly ScriptedNvda nvda;
        private readonly AnnouncementQueue queue;
        private readonly ControlledFeed feed = new();
        private readonly Channel<HotkeyCommand> commands = Channel.CreateUnbounded<HotkeyCommand>();
        private readonly Task run;
        private long revision;

        public Simulation(ScriptedNvda nvda)
        {
            this.nvda = nvda;
            var guard = new AllowOutput();
            var client = new NvdaControllerClient(nvda);
            queue = new AnnouncementQueue(new WrittenSpeechBackend(client, new MessageHistory(guard)), guard);
            var map = new FixedMap(ServiceMapIndex.Parse(new MemoryStream(Encoding.UTF8.GetBytes(ServiceMapStoreTests.MotorwayIndex))));
            var settings = new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric);
            var application = new ApplicationLifecycle(feed, queue, settings, guard,
                new TelemetryRuleEngine(
                    [new FuelWarningRule(OutputLanguage.German)],
                    [new ServiceAheadRule(map, settings.ServiceAnnouncements, OutputLanguage.German, UnitSystem.Metric)]),
                serviceMap: map);
            run = application.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        }

        public async Task DriveToAnnouncementAsync()
        {
            for (var x = 0d; x <= 1300; x += 10) await SendAsync(x, fuelLitres: 50);
        }

        public Task SendAsync(double x, double fuelLitres) => feed.SendAsync(new TelemetrySnapshot(
            TelemetryStatus.Live, ++revision, 25, Fuel: new FuelTelemetry(fuelLitres, 100),
            World: new WorldPlacementTelemetry(x, 0, 2, East)));

        public void Press(HotkeyCommand command) => commands.Writer.TryWrite(command);

        public async Task WaitForSpokenAsync(int count)
        {
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (nvda.Spoken.Count < count)
            {
                Assert.True(waited.Elapsed < TimeSpan.FromSeconds(5), "NVDA did not speak the expected messages.");
                await Task.Delay(5);
            }
        }

        public async ValueTask DisposeAsync()
        {
            nvda.ReleaseSpeech();
            commands.Writer.TryComplete();
            feed.Complete();
            await run.WaitAsync(TimeSpan.FromSeconds(10));
            await queue.DisposeAsync();
        }
    }

    private sealed class ControlledFeed : ITelemetryFeed
    {
        private readonly Channel<TelemetryUpdate> updates = Channel.CreateUnbounded<TelemetryUpdate>();
        private readonly Channel<bool> processed = Channel.CreateUnbounded<bool>();
        private TelemetrySnapshot current = new(TelemetryStatus.Disconnected, 0, null);

        public TelemetrySnapshot Current => Volatile.Read(ref current);

        public IAsyncEnumerable<TelemetryUpdate> Updates => Read();

        public async Task SendAsync(TelemetrySnapshot snapshot)
        {
            Volatile.Write(ref current, snapshot);
            updates.Writer.TryWrite(new TelemetryUpdate(snapshot));
            await processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        }

        public void Complete() => updates.Writer.TryComplete();

        private async IAsyncEnumerable<TelemetryUpdate> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await foreach (var update in updates.Reader.ReadAllAsync(cancellationToken))
            {
                yield return update;
                processed.Writer.TryWrite(true);
            }
        }
    }

    private sealed class FixedMap(ServiceMapIndex index) : IServiceMapSource
    {
        public ServiceMapState State => ServiceMapState.Ready;

        public ServiceMapIndex? Index => index;
    }

    private sealed class AllowOutput : IOutputGuard
    {
        public bool IsOutputAllowed => true;
    }
}
