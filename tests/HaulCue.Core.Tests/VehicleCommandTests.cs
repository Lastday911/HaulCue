namespace HaulCue.Core.Tests;

public sealed class VehicleCommandTests
{
    [Theory]
    [InlineData(OutputLanguage.German, "Motor an. Feststellbremse angezogen. Blinker links an. Blinker rechts aus. Warnblinker aus. Standlicht an. Abblendlicht an. Fernlicht aus. Scheibenwischer an.")]
    [InlineData(OutputLanguage.English, "Engine on. Parking brake applied. Left indicator on. Right indicator off. Hazard lights off. Parking lights on. Low beam on. High beam off. Wipers on.")]
    public void Vehicle_query_reports_each_confirmed_state_in_order(OutputLanguage language, string expected)
    {
        var state = VehicleState.EngineEnabled | VehicleState.ParkingBrake | VehicleState.LeftBlinker
            | VehicleState.ParkingLights | VehicleState.LowBeam | VehicleState.WipersActive;
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0, Vehicle: new(state, WiperLevel: 1));
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.Vehicle, snapshot, language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Motor aus. Feststellbremse gelöst. Blinker links aus. Blinker rechts aus. Warnblinker aus. Standlicht aus. Abblendlicht aus. Fernlicht aus. Scheibenwischer aus.")]
    [InlineData(OutputLanguage.English, "Engine off. Parking brake released. Left indicator off. Right indicator off. Hazard lights off. Parking lights off. Low beam off. High beam off. Wipers off.")]
    public void Explicit_zero_state_is_off_not_unavailable(OutputLanguage language, string expected)
    {
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.Vehicle,
            new(TelemetryStatus.Live, 1, 0, Vehicle: new(VehicleState.None, WiperLevel: 0)), language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Motor nicht verfügbar. Feststellbremse nicht verfügbar. Blinker links nicht verfügbar. Blinker rechts nicht verfügbar. Warnblinker nicht verfügbar. Standlicht nicht verfügbar. Abblendlicht nicht verfügbar. Fernlicht nicht verfügbar. Scheibenwischer nicht verfügbar.")]
    [InlineData(OutputLanguage.English, "Engine unavailable. Parking brake unavailable. Left indicator unavailable. Right indicator unavailable. Hazard lights unavailable. Parking lights unavailable. Low beam unavailable. High beam unavailable. Wipers unavailable.")]
    public void Missing_state_never_becomes_off(OutputLanguage language, string expected)
    {
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.Vehicle,
            new(TelemetryStatus.Live, 1, 0), language).Text);
    }

    [Theory]
    [InlineData(VehicleState.WipersActive, 0)]
    [InlineData(VehicleState.None, 1)]
    [InlineData(VehicleState.WipersActive, -1)]
    [InlineData(VehicleState.None, 2)]
    public void Contradictory_or_unsupported_wiper_level_does_not_invent_a_state(VehicleState state, int level)
    {
        var text = CommandHandler.Execute(HotkeyCommand.Vehicle,
            new(TelemetryStatus.Live, 1, 0, Vehicle: new(state, WiperLevel: level)), OutputLanguage.German).Text;
        Assert.EndsWith("Scheibenwischer nicht verfügbar.", text);
    }

    [Fact]
    public void Both_indicators_do_not_imply_hazard_lights_and_hazards_do_not_imply_a_blink_phase()
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            Vehicle: new(VehicleState.LeftBlinker | VehicleState.RightBlinker));
        Assert.Contains("Blinker links an. Blinker rechts an. Warnblinker aus.",
            CommandHandler.Execute(HotkeyCommand.Vehicle, snapshot, OutputLanguage.German).Text);
        Assert.Contains("Blinker links aus. Blinker rechts aus. Warnblinker an.",
            CommandHandler.Execute(HotkeyCommand.Vehicle, snapshot with { Vehicle = new(VehicleState.HazardWarning) }, OutputLanguage.German).Text);
    }

    [Fact]
    public void A_valid_boolean_wiper_level_can_be_used_without_other_state_flags()
    {
        var text = CommandHandler.Execute(HotkeyCommand.Vehicle,
            new(TelemetryStatus.Live, 1, 0, Vehicle: new(WiperLevel: 1)), OutputLanguage.English).Text;
        Assert.StartsWith("Engine unavailable.", text);
        Assert.EndsWith("Wipers on.", text);
    }
}
