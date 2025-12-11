namespace HaulCue.Core.Tests;

public sealed class FuelDistanceCommandTests
{
    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric,
        "Kraftstoff 50 Prozent. Vorhandene Menge 250 Liter. Tankkapazität 500 Liter. Geschätzte Reichweite 123 Kilometer.",
        "LKW-Kilometerstand 10000 Kilometer. Strecke dieser Sitzung 1 Kilometer.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric,
        "Fuel 50 percent. Amount remaining 250 liters. Tank capacity 500 liters. Estimated range 123 kilometers.",
        "Truck odometer 10000 kilometers. Distance this session 1 kilometer.")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial,
        "Kraftstoff 50 Prozent. Vorhandene Menge 66 US-Gallonen. Tankkapazität 132,1 US-Gallonen. Geschätzte Reichweite 76,7 Meilen.",
        "LKW-Kilometerstand 6214 Meilen. Strecke dieser Sitzung 3281 Fuß.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial,
        "Fuel 50 percent. Amount remaining 66 US gallons. Tank capacity 132.1 US gallons. Estimated range 76.7 miles.",
        "Truck odometer 6214 miles. Distance this session 3281 feet.")]
    public void Fuel_and_distance_queries_use_distinct_labels_and_selected_units(
        OutputLanguage language, UnitSystem units, string fuel, string distance)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            TruckOdometerMetres: 10000000, SessionDistanceMetres: 1000,
            Fuel: new FuelTelemetry(250, 500, EstimatedRangeMetres: 123400));
        Assert.Equal(new Announcement(MessagePriority.Manual, fuel),
            CommandHandler.Execute(HotkeyCommand.Fuel, snapshot, language, units));
        Assert.Equal(new Announcement(MessagePriority.Manual, distance),
            CommandHandler.Execute(HotkeyCommand.Distance, snapshot, language, units));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0d)]
    [InlineData(-1d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Invalid_capacity_never_produces_a_percentage_or_a_zero_capacity(double? capacity)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            Fuel: new FuelTelemetry(50, capacity, AverageConsumptionLitresPerMetre: .0003));
        Assert.Equal("Kraftstoff nicht verfügbar. Vorhandene Menge 50 Liter. Tankkapazität nicht verfügbar. Geschätzte Reichweite nicht verfügbar.",
            CommandHandler.Execute(HotkeyCommand.Fuel, snapshot, OutputLanguage.German).Text);
    }

    [Theory]
    [InlineData(null, "nicht verfügbar")]
    [InlineData(-1d, "nicht verfügbar")]
    [InlineData(double.NaN, "nicht verfügbar")]
    [InlineData(double.PositiveInfinity, "nicht verfügbar")]
    [InlineData(150d, "150 Liter")]
    public void Invalid_or_excess_amount_never_produces_a_fabricated_percentage(double? amount, string amountText)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            Fuel: new FuelTelemetry(amount, 100));
        Assert.Equal($"Kraftstoff nicht verfügbar. Vorhandene Menge {amountText}. Tankkapazität 100 Liter. Geschätzte Reichweite nicht verfügbar.",
            CommandHandler.Execute(HotkeyCommand.Fuel, snapshot, OutputLanguage.German).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Kraftstoff 0 Prozent. Vorhandene Menge 0 Liter. Tankkapazität 100 Liter. Geschätzte Reichweite 0 Meter.")]
    [InlineData(OutputLanguage.English, "Fuel 0 percent. Amount remaining 0 liters. Tank capacity 100 liters. Estimated range 0 meters.")]
    public void An_empty_tank_and_zero_range_are_known_values(OutputLanguage language, string expected)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            Fuel: new FuelTelemetry(0, 100, EstimatedRangeMetres: 0));
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.Fuel, snapshot, language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German,
        "Kraftstoff nicht verfügbar. Vorhandene Menge nicht verfügbar. Tankkapazität nicht verfügbar. Geschätzte Reichweite nicht verfügbar.",
        "LKW-Kilometerstand nicht verfügbar. Strecke dieser Sitzung 0 Meter.")]
    [InlineData(OutputLanguage.English,
        "Fuel unavailable. Amount remaining unavailable. Tank capacity unavailable. Estimated range unavailable.",
        "Truck odometer unavailable. Distance this session 0 meters.")]
    public void Missing_fuel_and_odometer_do_not_hide_the_session_distance(OutputLanguage language, string fuel, string distance)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0);
        Assert.Equal(fuel, CommandHandler.Execute(HotkeyCommand.Fuel, snapshot, language).Text);
        Assert.Equal(distance, CommandHandler.Execute(HotkeyCommand.Distance, snapshot, language).Text);
    }

    [Theory]
    [InlineData(-1d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Invalid_distances_and_sdk_range_are_unavailable(double value)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            TruckOdometerMetres: value, SessionDistanceMetres: value,
            Fuel: new FuelTelemetry(50, 100, EstimatedRangeMetres: value));
        Assert.Equal("LKW-Kilometerstand nicht verfügbar. Strecke dieser Sitzung nicht verfügbar.",
            CommandHandler.Execute(HotkeyCommand.Distance, snapshot, OutputLanguage.German).Text);
        Assert.EndsWith("Geschätzte Reichweite nicht verfügbar.",
            CommandHandler.Execute(HotkeyCommand.Fuel, snapshot, OutputLanguage.German).Text);
    }

    [Fact]
    public void Large_valid_fuel_values_do_not_overflow_when_calculating_the_ratio()
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            Fuel: new FuelTelemetry(double.MaxValue / 2, double.MaxValue));
        Assert.StartsWith("Fuel 50 percent.",
            CommandHandler.Execute(HotkeyCommand.Fuel, snapshot, OutputLanguage.English).Text);
    }
}
