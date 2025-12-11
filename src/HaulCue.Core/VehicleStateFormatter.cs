namespace HaulCue.Core;

public sealed class VehicleStateFormatter
{
    private readonly OutputLanguage language;
    private readonly bool omitUnavailable;

    public VehicleStateFormatter(OutputLanguage language, bool omitUnavailable = false)
    {
        if (!Enum.IsDefined(language)) throw new ArgumentOutOfRangeException(nameof(language));
        this.language = language;
        this.omitUnavailable = omitUnavailable;
    }

    public string Format(VehicleTelemetry? vehicle)
    {
        bool? State(VehicleState flag) => vehicle?.State is { } state ? (state & flag) != 0 : null;
        return QueryText.Join(
            Field("Motor", "Engine", State(VehicleState.EngineEnabled)),
            Field("Feststellbremse", "Parking brake", State(VehicleState.ParkingBrake), parkingBrake: true),
            Field("Blinker links", "Left indicator", State(VehicleState.LeftBlinker)),
            Field("Blinker rechts", "Right indicator", State(VehicleState.RightBlinker)),
            Field("Warnblinker", "Hazard lights", State(VehicleState.HazardWarning)),
            Field("Standlicht", "Parking lights", State(VehicleState.ParkingLights)),
            Field("Abblendlicht", "Low beam", State(VehicleState.LowBeam)),
            Field("Fernlicht", "High beam", State(VehicleState.HighBeam)),
            Field("Scheibenwischer", "Wipers", Wipers(vehicle)));
    }

    private static bool? Wipers(VehicleTelemetry? vehicle)
    {
        bool? state = vehicle?.State is { } flags ? (flags & VehicleState.WipersActive) != 0 : null;
        // The SDK wiper channel is boolean. The plugin's normalized level is 0/1,
        // not evidence of a real intermittent/speed setting.
        if (vehicle?.WiperLevel is not { } level) return state;
        if (level is not (0 or 1)) return null;
        var enabled = level == 1;
        return state is not null && state != enabled ? null : enabled;
    }

    private string Field(string german, string english, bool? enabled, bool parkingBrake = false)
    {
        if (enabled is null && omitUnavailable) return "";
        var state = enabled switch
        {
            null => Word("nicht verfügbar", "unavailable"),
            true => parkingBrake ? Word("angezogen", "applied") : Word("an", "on"),
            false => parkingBrake ? Word("gelöst", "released") : Word("aus", "off"),
        };
        return Word(german, english) + " " + state + ".";
    }

    private string Word(string german, string english) => language == OutputLanguage.English ? english : german;
}
