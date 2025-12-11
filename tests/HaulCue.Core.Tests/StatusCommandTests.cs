namespace HaulCue.Core.Tests;

public sealed class StatusCommandTests
{
    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric, "80 Kilometer pro Stunde. Gang 12. Tempomat aktiv, 90 Kilometer pro Stunde. Kraftstoff 50 Prozent. Reststrecke 1 Kilometer. Restzeit 1 Stunde.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric, "80 kilometers per hour. Gear 12. Cruise control active, 90 kilometers per hour. Fuel 50 percent. Remaining distance 1 kilometer. Remaining time 1 hour.")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial, "50 Meilen pro Stunde. Gang 12. Tempomat aktiv, 56 Meilen pro Stunde. Kraftstoff 50 Prozent. Reststrecke 3281 Fuß. Restzeit 1 Stunde.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial, "50 miles per hour. Gear 12. Cruise control active, 56 miles per hour. Fuel 50 percent. Remaining distance 3281 feet. Remaining time 1 hour.")]
    public void Short_status_contains_only_core_values_when_nothing_is_critical(OutputLanguage language, UnitSystem units, string expected)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 80 / 3.6,
            Driving: new(DisplayedGear: 12, CruiseSpeedMetresPerSecond: 25), Fuel: new(250, 500),
            Navigation: new(1000, 3600, 20), Wear: new(.1, .2, .3, .4, .49), Vehicle: new(VehicleState.ParkingBrake));
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.ShortStatus, snapshot, language, units).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "0 Kilometer pro Stunde. Höchster LKW-Verschleiß: Getriebe, 75 Prozent. Anhänger 3. Fahrgestellverschleiß 60 Prozent. Frachtschaden 70 Prozent. Frachtschaden des Auftrags 80 Prozent.")]
    [InlineData(OutputLanguage.English, "0 kilometers per hour. Highest truck wear: Transmission, 75 percent. Trailer 3. Chassis wear 60 percent. Cargo damage 70 percent. Job cargo damage 80 percent.")]
    public void Short_status_selects_highest_truck_component_and_keeps_critical_cargo_separate(OutputLanguage language, string expected)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0, Wear: new(.6, .75, .75, .2, .3),
            Job: new(true, CargoDamageRatio: .8), Trailers: [new(2, true, .1, .6, .49, .7)]);
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.ShortStatus, snapshot, language).Text);
    }

    [Theory]
    [InlineData(.4999, "0 Kilometer pro Stunde.")]
    [InlineData(.5, "0 Kilometer pro Stunde. Höchster LKW-Verschleiß: Motor, 50 Prozent.")]
    [InlineData(double.NaN, "0 Kilometer pro Stunde.")]
    [InlineData(1.1, "0 Kilometer pro Stunde.")]
    public void Criticality_uses_valid_unrounded_values(double wear, string expected)
    {
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.ShortStatus,
            new(TelemetryStatus.Live, 1, 0, Wear: new(wear)), OutputLanguage.German).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Telemetrie verbunden. 36 Kilometer pro Stunde. Gang 2. Tempomat aus. Kraftstoff 50 Prozent. Vorhandene Menge 5 Liter. Tankkapazität 10 Liter. LKW-Kilometerstand 2 Kilometer. Strecke dieser Sitzung 100 Meter. Reststrecke 500 Meter. Restzeit 1 Minute. Auftrag aktiv. Fracht Fish. LKW-Verschleiß. Motor 10 Prozent. Anhänger 2. Nicht verbunden. Frachtschaden 20 Prozent. Scheibenwischer an.")]
    [InlineData(OutputLanguage.English, "Telemetry connected. 36 kilometers per hour. Gear 2. Cruise control off. Fuel 50 percent. Amount remaining 5 liters. Tank capacity 10 liters. Truck odometer 2 kilometers. Distance this session 100 meters. Remaining distance 500 meters. Remaining time 1 minute. Active job. Cargo Fish. Truck wear. Engine 10 percent. Trailer 2. Not attached. Cargo damage 20 percent. Wipers on.")]
    public void Full_status_follows_all_nine_sections_and_skips_individual_missing_values(OutputLanguage language, string expected)
    {
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.FullStatus, CompleteSnapshot(), language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Keine Statuswerte verfügbar.", "Telemetrie verbunden.")]
    [InlineData(OutputLanguage.English, "No status values available.", "Telemetry connected.")]
    public void Empty_optional_sections_leave_no_labels_or_punctuation(OutputLanguage language, string shortText, string fullText)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, double.NaN, SessionDistanceMetres: double.NaN,
            Driving: new(CruiseSpeedMetresPerSecond: double.PositiveInfinity), Fuel: new(100, 0),
            Job: new(null), Wear: new(double.NaN), Vehicle: new(WiperLevel: -1));
        // A valid fuel amount is still useful in the full status, even without a ratio.
        Assert.Equal(shortText, CommandHandler.Execute(HotkeyCommand.ShortStatus, snapshot, language).Text);
        Assert.Equal(fullText, CommandHandler.Execute(HotkeyCommand.FullStatus, snapshot with { Fuel = null }, language).Text);
    }

    [Fact]
    public void Paused_full_status_prefix_is_once_and_all_ten_trailers_remain_ordered()
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Paused, 1, 0,
            Trailers: Enumerable.Range(0, 10).Reverse().Select(i => new TrailerTelemetry(i, true, CargoDamageRatio: .1)).ToArray());
        var text = CommandHandler.Execute(HotkeyCommand.FullStatus, snapshot, OutputLanguage.English).Text;
        Assert.StartsWith("Game paused. Telemetry connected.", text);
        var previous = -1;
        for (var i = 1; i <= 10; i++)
        {
            var next = text.IndexOf($"Trailer {i}.", StringComparison.Ordinal);
            Assert.True(next > previous);
            previous = next;
        }
        Assert.DoesNotContain("unavailable", text);
    }

    [Fact]
    public void Short_status_omits_disabled_cruise_and_does_not_infer_critical_vehicle_states()
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, -8 / 3.6,
            Driving: new(DisplayedGear: -1, CruiseSpeedMetresPerSecond: 0), Vehicle: new(VehicleState.ParkingBrake));
        Assert.Equal("Rückwärtsfahrt, 8 Kilometer pro Stunde. Rückwärtsgang.",
            CommandHandler.Execute(HotkeyCommand.ShortStatus, snapshot, OutputLanguage.German).Text);
    }

    private static TelemetrySnapshot CompleteSnapshot() => new(TelemetryStatus.Live, 1, 10,
        TruckOdometerMetres: 2000, SessionDistanceMetres: 100,
        Driving: new(DisplayedGear: 2, CruiseSpeedMetresPerSecond: 0), Fuel: new(5, 10), Navigation: new(500, 60),
        Job: new(true, CargoName: new("Fish")), Wear: new(.1), Vehicle: new(WiperLevel: 1),
        Trailers: [new(1, false, CargoDamageRatio: .2)]);
}
