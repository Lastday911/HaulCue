namespace HaulCue.Core.Tests;

public sealed class DrivingNavigationCommandTests
{
    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric, "80 Kilometer pro Stunde. Gang 12. Tempomat aktiv, 90 Kilometer pro Stunde.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric, "80 kilometers per hour. Gear 12. Cruise control active, 90 kilometers per hour.")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial, "50 Meilen pro Stunde. Gang 12. Tempomat aktiv, 56 Meilen pro Stunde.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial, "50 miles per hour. Gear 12. Cruise control active, 56 miles per hour.")]
    public void Driving_query_speaks_speed_displayed_gear_and_active_cruise_control(
        OutputLanguage language, UnitSystem units, string expected)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 80 / 3.6,
            Driving: new DrivingTelemetry(DisplayedGear: 12, SelectedGear: 6, CruiseSpeedMetresPerSecond: 25));

        Assert.Equal(new Announcement(MessagePriority.Manual, expected),
            CommandHandler.Execute(HotkeyCommand.Speed, snapshot, language, units));
    }

    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric, "Reststrecke 12,3 Kilometer. Restzeit 1 Stunde und 1 Minute. Tempolimit 80 Kilometer pro Stunde.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric, "Remaining distance 12.3 kilometers. Remaining time 1 hour and 1 minute. Speed limit 80 kilometers per hour.")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial, "Reststrecke 7,6 Meilen. Restzeit 1 Stunde und 1 Minute. Tempolimit 50 Meilen pro Stunde.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial, "Remaining distance 7.6 miles. Remaining time 1 hour and 1 minute. Speed limit 50 miles per hour.")]
    public void Navigation_query_speaks_distance_time_and_limit_independently_of_language(
        OutputLanguage language, UnitSystem units, string expected)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            Navigation: new NavigationTelemetry(12300, 3660, 80 / 3.6));

        Assert.Equal(new Announcement(MessagePriority.Manual, expected),
            CommandHandler.Execute(HotkeyCommand.Navigation, snapshot, language, units));
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Rückwärtsfahrt, 8 Kilometer pro Stunde. Rückwärtsgang. Tempomat aus.", "0 Kilometer pro Stunde. Leerlauf. Tempomat aus.")]
    [InlineData(OutputLanguage.English, "Reversing, 8 kilometers per hour. Reverse gear. Cruise control off.", "0 kilometers per hour. Neutral. Cruise control off.")]
    public void Reverse_and_neutral_do_not_fall_back_to_a_different_selected_gear(
        OutputLanguage language, string reverse, string neutral)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, -8 / 3.6,
            Driving: new DrivingTelemetry(DisplayedGear: -1, SelectedGear: 3, CruiseSpeedMetresPerSecond: 0));
        Assert.Equal(reverse, CommandHandler.Execute(HotkeyCommand.Speed, snapshot, language).Text);
        Assert.Equal(neutral, CommandHandler.Execute(HotkeyCommand.Speed,
            snapshot with { SpeedMetresPerSecond = 0, Driving = snapshot.Driving! with { DisplayedGear = 0 } }, language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Rückwärtsfahrt, 0 Kilometer pro Stunde. Rückwärtsgang. Tempomat aus.", "0 Kilometer pro Stunde. Leerlauf. Tempomat aus.")]
    [InlineData(OutputLanguage.English, "Reversing, 0 kilometers per hour. Reverse gear. Cruise control off.", "0 kilometers per hour. Neutral. Cruise control off.")]
    public void The_driving_query_tells_backward_creep_from_a_standing_truck_with_sensor_noise(
        OutputLanguage language, string creeping, string standing)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, -0.1,
            Driving: new DrivingTelemetry(DisplayedGear: -1, SelectedGear: -1, CruiseSpeedMetresPerSecond: 0));

        Assert.Equal(creeping, CommandHandler.Execute(HotkeyCommand.Speed, snapshot, language).Text);
        Assert.Equal(standing, CommandHandler.Execute(HotkeyCommand.Speed,
            snapshot with { SpeedMetresPerSecond = -0.003, Driving = snapshot.Driving! with { DisplayedGear = 0 } }, language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Geschwindigkeit nicht verfügbar. Gang nicht verfügbar. Tempomat nicht verfügbar.", "Reststrecke nicht verfügbar. Restzeit nicht verfügbar. Tempolimit nicht verfügbar.")]
    [InlineData(OutputLanguage.English, "Speed unavailable. Gear unavailable. Cruise control unavailable.", "Remaining distance unavailable. Remaining time unavailable. Speed limit unavailable.")]
    public void Missing_fields_are_named_instead_of_becoming_zero(OutputLanguage language, string driving, string navigation)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, null);
        Assert.Equal(driving, CommandHandler.Execute(HotkeyCommand.Speed, snapshot, language).Text);
        Assert.Equal(navigation, CommandHandler.Execute(HotkeyCommand.Navigation, snapshot, language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Spiel pausiert. ")]
    [InlineData(OutputLanguage.English, "Game paused. ")]
    public void Pause_keeps_the_values_and_prefixes_each_query(OutputLanguage language, string prefix)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 20,
            Driving: new DrivingTelemetry(DisplayedGear: 3, CruiseSpeedMetresPerSecond: 0),
            Navigation: new NavigationTelemetry(100, 60, 20));
        foreach (var command in new[] { HotkeyCommand.Speed, HotkeyCommand.Navigation })
        {
            Assert.Equal(prefix + CommandHandler.Execute(command, snapshot, language).Text,
                CommandHandler.Execute(command, snapshot with { Status = TelemetryStatus.Paused }, language).Text);
        }
    }

    [Theory]
    [InlineData(TelemetryStatus.Stale)]
    [InlineData(TelemetryStatus.Disconnected)]
    [InlineData(TelemetryStatus.Incompatible)]
    [InlineData(TelemetryStatus.Failed)]
    public void Unavailable_telemetry_never_speaks_payload_left_in_the_snapshot(TelemetryStatus status)
    {
        var snapshot = new TelemetrySnapshot(status, 2, 20,
            Driving: new DrivingTelemetry(DisplayedGear: 3, CruiseSpeedMetresPerSecond: 0),
            Navigation: new NavigationTelemetry(100, 60, 20), Fuel: new(100, 200),
            TruckOdometerMetres: 100000, SessionDistanceMetres: 1000, Job: new(true, Income: 1234),
            Wear: new(.1, .2, .3, .4, .5), Trailers: [new(0, true, .1, .2, .3, .4)]);
        foreach (var command in new[] { HotkeyCommand.Speed, HotkeyCommand.Navigation, HotkeyCommand.Fuel,
                     HotkeyCommand.Distance, HotkeyCommand.Job, HotkeyCommand.Damage, HotkeyCommand.Trailers })
        {
            Assert.Equal("Telemetrie nicht verfügbar.", CommandHandler.Execute(command, snapshot, OutputLanguage.German).Text);
            Assert.Equal("Telemetry unavailable.", CommandHandler.Execute(command, snapshot, OutputLanguage.English).Text);
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1d)]
    [InlineData(double.MaxValue)]
    public void Invalid_cruise_and_limit_values_are_not_spoken_as_reverse_or_zero(double value)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, double.NaN,
            Driving: new DrivingTelemetry(SelectedGear: 7, CruiseSpeedMetresPerSecond: value),
            Navigation: new NavigationTelemetry(null, 60, value));
        Assert.Equal("Geschwindigkeit nicht verfügbar. Gang 7. Tempomat nicht verfügbar.",
            CommandHandler.Execute(HotkeyCommand.Speed, snapshot, OutputLanguage.German).Text);
        Assert.Equal("Reststrecke nicht verfügbar. Restzeit 1 Minute. Tempolimit nicht verfügbar.",
            CommandHandler.Execute(HotkeyCommand.Navigation, snapshot, OutputLanguage.German).Text);
    }

    [Fact]
    public void Zero_route_values_remain_values_but_zero_limit_does_not_claim_an_unrestricted_road()
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            Navigation: new NavigationTelemetry(0, 0, 0));
        Assert.Equal("Reststrecke 0 Meter. Restzeit 0 Minuten. Tempolimit nicht verfügbar.",
            CommandHandler.Execute(HotkeyCommand.Navigation, snapshot, OutputLanguage.German).Text);
    }
}
