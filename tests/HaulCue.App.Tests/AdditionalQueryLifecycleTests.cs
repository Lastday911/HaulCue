using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App.Tests;

public sealed class AdditionalQueryLifecycleTests
{
    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric, "36 Kilometer pro Stunde.", "Telemetrie verbunden. 36 Kilometer pro Stunde. Strecke dieser Sitzung 0 Meter.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric, "36 kilometers per hour.", "Telemetry connected. 36 kilometers per hour. Distance this session 0 meters.")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial, "22 Meilen pro Stunde.", "Telemetrie verbunden. 22 Meilen pro Stunde. Strecke dieser Sitzung 0 Fuß.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial, "22 miles per hour.", "Telemetry connected. 22 miles per hour. Distance this session 0 feet.")]
    public async Task Both_status_queries_reach_speech_with_common_guards(OutputLanguage language, UnitSystem units, string shortText, string fullText)
    {
        await VerifyQueryAsync(HotkeyCommand.ShortStatus, new(TelemetryStatus.Live, 1, 10), language, units, shortText);
        await VerifyQueryAsync(HotkeyCommand.FullStatus, new(TelemetryStatus.Live, 1, 10), language, units, fullText);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Motor aus. Feststellbremse gelöst. Blinker links aus. Blinker rechts aus. Warnblinker aus. Standlicht aus. Abblendlicht aus. Fernlicht aus. Scheibenwischer aus.")]
    [InlineData(OutputLanguage.English, "Engine off. Parking brake released. Left indicator off. Right indicator off. Hazard lights off. Parking lights off. Low beam off. High beam off. Wipers off.")]
    public async Task Vehicle_query_uses_the_real_queue_and_common_guards(OutputLanguage language, string expected)
    {
        await VerifyQueryAsync(HotkeyCommand.Vehicle,
            new(TelemetryStatus.Live, 1, 0, Vehicle: new(VehicleState.None)), language, UnitSystem.Metric, expected);
    }

    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric,
        "Kraftstoff 50 Prozent. Vorhandene Menge 250 Liter. Tankkapazität 500 Liter. Geschätzte Reichweite 1 Kilometer.",
        "LKW-Kilometerstand 10000 Kilometer. Strecke dieser Sitzung 1 Kilometer.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric,
        "Fuel 50 percent. Amount remaining 250 liters. Tank capacity 500 liters. Estimated range 1 kilometer.",
        "Truck odometer 10000 kilometers. Distance this session 1 kilometer.")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial,
        "Kraftstoff 50 Prozent. Vorhandene Menge 66 US-Gallonen. Tankkapazität 132,1 US-Gallonen. Geschätzte Reichweite 3281 Fuß.",
        "LKW-Kilometerstand 6214 Meilen. Strecke dieser Sitzung 3281 Fuß.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial,
        "Fuel 50 percent. Amount remaining 66 US gallons. Tank capacity 132.1 US gallons. Estimated range 3281 feet.",
        "Truck odometer 6214 miles. Distance this session 3281 feet.")]
    public async Task Fuel_and_distance_reach_speech_with_pause_stale_and_secure_screen_guards(
        OutputLanguage language, UnitSystem units, string fuel, string distance)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            TruckOdometerMetres: 10000000, SessionDistanceMetres: 1000,
            Fuel: new FuelTelemetry(250, 500, EstimatedRangeMetres: 1000));
        await VerifyQueryAsync(HotkeyCommand.Fuel, snapshot, language, units, fuel);
        await VerifyQueryAsync(HotkeyCommand.Distance, snapshot, language, units, distance);
    }

    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric,
        "Auftrag aktiv. Fracht Fish. Frachtmasse 1000 Kilogramm. Ausgangsstadt Kiel. Ausgangsfirma nicht verfügbar. Zielstadt Oslo. Zielfirma nicht verfügbar. Erwartetes Entgelt 1 Euro. Lieferfrist in 1 Stunde. Geplante Auftragsstrecke 1 Kilometer.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric,
        "Active job. Cargo Fish. Cargo mass 1000 kilograms. Source city Kiel. Source company unavailable. Destination city Oslo. Destination company unavailable. Expected income 1 euro. Delivery deadline in 1 hour. Planned job distance 1 kilometer.")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial,
        "Auftrag aktiv. Fracht Fish. Frachtmasse 2205 Pfund. Ausgangsstadt Kiel. Ausgangsfirma nicht verfügbar. Zielstadt Oslo. Zielfirma nicht verfügbar. Erwartetes Entgelt 1 Euro. Lieferfrist in 1 Stunde. Geplante Auftragsstrecke 3281 Fuß.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial,
        "Active job. Cargo Fish. Cargo mass 2205 pounds. Source city Kiel. Source company unavailable. Destination city Oslo. Destination company unavailable. Expected income 1 euro. Delivery deadline in 1 hour. Planned job distance 3281 feet.")]
    public async Task Job_reaches_speech_with_missing_companies_and_common_guards(
        OutputLanguage language, UnitSystem units, string expected)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            Job: new JobTelemetry(true, Income: 1, PlannedDistanceMetres: 1000, CargoMassKilograms: 1000,
                RemainingDeliveryTimeMinutes: 60, CargoName: new("Fish"), SourceCity: new("Kiel"), DestinationCity: new("Oslo")));
        await VerifyQueryAsync(HotkeyCommand.Job, snapshot, language, units, expected);
    }

    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric,
        "LKW-Verschleiß. Motor 1 Prozent. Getriebe 2 Prozent. Kabine 3 Prozent. Fahrgestell 4 Prozent. Räder 5 Prozent.",
        "Anhänger 1. Verbunden. Aufbauverschleiß 10 Prozent. Fahrgestellverschleiß 20 Prozent. Radverschleiß 30 Prozent. Frachtschaden 40 Prozent. Frachtschaden des Auftrags 50 Prozent.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric,
        "Truck wear. Engine 1 percent. Transmission 2 percent. Cabin 3 percent. Chassis 4 percent. Wheels 5 percent.",
        "Trailer 1. Attached. Body wear 10 percent. Chassis wear 20 percent. Wheel wear 30 percent. Cargo damage 40 percent. Job cargo damage 50 percent.")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial,
        "LKW-Verschleiß. Motor 1 Prozent. Getriebe 2 Prozent. Kabine 3 Prozent. Fahrgestell 4 Prozent. Räder 5 Prozent.",
        "Anhänger 1. Verbunden. Aufbauverschleiß 10 Prozent. Fahrgestellverschleiß 20 Prozent. Radverschleiß 30 Prozent. Frachtschaden 40 Prozent. Frachtschaden des Auftrags 50 Prozent.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial,
        "Truck wear. Engine 1 percent. Transmission 2 percent. Cabin 3 percent. Chassis 4 percent. Wheels 5 percent.",
        "Trailer 1. Attached. Body wear 10 percent. Chassis wear 20 percent. Wheel wear 30 percent. Cargo damage 40 percent. Job cargo damage 50 percent.")]
    public async Task Wear_and_trailers_reach_speech_as_separate_categories_with_common_guards(
        OutputLanguage language, UnitSystem units, string wear, string trailers)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0, Wear: new(.01, .02, .03, .04, .05),
            Job: new(true, CargoDamageRatio: .5), Trailers: [new(0, true, .1, .2, .3, .4)]);
        await VerifyQueryAsync(HotkeyCommand.Damage, snapshot, language, units, wear);
        await VerifyQueryAsync(HotkeyCommand.Trailers, snapshot, language, units, trailers);
    }

    private static async Task VerifyQueryAsync(HotkeyCommand command, TelemetrySnapshot snapshot,
        OutputLanguage language, UnitSystem units, string expected)
    {
        var telemetry = new SyntheticTelemetryFeed(snapshot);
        var speech = new RecordingSpeechBackend();
        var guard = new OutputGuard();
        await using var output = new AnnouncementQueue(speech, guard);
        var application = new ApplicationLifecycle(telemetry, output,
            new EffectiveSettings(language == OutputLanguage.English ? ConfiguredLanguage.English : ConfiguredLanguage.German, units), guard);

        await application.ExecuteAsync(command);
        await telemetry.PublishAsync(snapshot with { Status = TelemetryStatus.Paused, Revision = 2 });
        await application.ExecuteAsync(command);
        await telemetry.PublishAsync(snapshot with { Status = TelemetryStatus.Stale, Revision = 3 });
        await application.ExecuteAsync(command);
        await telemetry.PublishAsync(snapshot with { Revision = 4 });
        await application.ExecuteAsync(command);
        guard.IsOutputAllowed = false;
        await application.ExecuteAsync(command);

        Assert.Equal([expected,
            (language == OutputLanguage.English ? "Game paused. " : "Spiel pausiert. ") + expected,
            language == OutputLanguage.English ? "Telemetry unavailable." : "Telemetrie nicht verfügbar.",
            expected], speech.Messages);
    }

    private sealed class OutputGuard : IOutputGuard
    {
        public bool IsOutputAllowed { get; set; } = true;
    }

    private sealed class RecordingSpeechBackend : ISpeechBackend
    {
        public List<string> Messages { get; } = [];
        public void EnsureAvailable() { }
        public void CancelSpeech() { }
        public ValueTask SpeakAsync(string text, MessagePriority priority, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Messages.Add(text);
            return ValueTask.CompletedTask;
        }
    }
}
