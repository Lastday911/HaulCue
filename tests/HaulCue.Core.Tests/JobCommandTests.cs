namespace HaulCue.Core.Tests;

public sealed class JobCommandTests
{
    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric,
        "Auftrag aktiv. Fracht Frozen fish. Frachtmasse 1000 Kilogramm. Ausgangsstadt Hamburg. Ausgangsfirma Nordic. Zielstadt Malmö. Zielfirma EuroGoodies. Erwartetes Entgelt 1234 Euro. Lieferfrist in 1 Stunde und 1 Minute. Geplante Auftragsstrecke 12,3 Kilometer.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric,
        "Active job. Cargo Frozen fish. Cargo mass 1000 kilograms. Source city Hamburg. Source company Nordic. Destination city Malmö. Destination company EuroGoodies. Expected income 1234 euros. Delivery deadline in 1 hour and 1 minute. Planned job distance 12.3 kilometers.")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial,
        "Auftrag aktiv. Fracht Frozen fish. Frachtmasse 2205 Pfund. Ausgangsstadt Hamburg. Ausgangsfirma Nordic. Zielstadt Malmö. Zielfirma EuroGoodies. Erwartetes Entgelt 1234 Euro. Lieferfrist in 1 Stunde und 1 Minute. Geplante Auftragsstrecke 7,6 Meilen.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial,
        "Active job. Cargo Frozen fish. Cargo mass 2205 pounds. Source city Hamburg. Source company Nordic. Destination city Malmö. Destination company EuroGoodies. Expected income 1234 euros. Delivery deadline in 1 hour and 1 minute. Planned job distance 7.6 miles.")]
    public void Active_job_has_stable_order_and_keeps_game_names(OutputLanguage language, UnitSystem units, string expected)
    {
        var job = new JobTelemetry(true, Income: 1234, PlannedDistanceMetres: 12300, CargoMassKilograms: 1000,
            RemainingDeliveryTimeMinutes: 61, CargoName: new("Frozen fish"), SourceCity: new("Hamburg"),
            SourceCompany: new("Nordic"), DestinationCity: new("Malmö"), DestinationCompany: new("EuroGoodies"));
        Assert.Equal(expected, Query(job, language, units));
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Kein aktiver Auftrag.", "Auftragsdaten nicht verfügbar.")]
    [InlineData(OutputLanguage.English, "No active job.", "Job data unavailable.")]
    public void An_explicitly_absent_job_is_not_confused_with_unknown_data(OutputLanguage language, string absent, string unknown)
    {
        Assert.Equal(absent, Query(new JobTelemetry(false, CargoName: new("OLD CARGO")), language));
        Assert.Equal(unknown, Query(new JobTelemetry(null, CargoName: new("OLD CARGO")), language));
        Assert.Equal(unknown, Query(null, language));
    }

    [Theory]
    [InlineData(OutputLanguage.German,
        "Auftrag aktiv. Fracht nicht verfügbar. Frachtmasse nicht verfügbar. Ausgangsstadt nicht verfügbar. Ausgangsfirma nicht verfügbar. Zielstadt nicht verfügbar. Zielfirma nicht verfügbar. Erwartetes Entgelt nicht verfügbar. Lieferfrist nicht verfügbar. Geplante Auftragsstrecke nicht verfügbar.")]
    [InlineData(OutputLanguage.English,
        "Active job. Cargo unavailable. Cargo mass unavailable. Source city unavailable. Source company unavailable. Destination city unavailable. Destination company unavailable. Expected income unavailable. Delivery deadline unavailable. Planned job distance unavailable.")]
    public void Partial_job_names_each_missing_field(OutputLanguage language, string expected)
    {
        Assert.Equal(expected, Query(new JobTelemetry(true, PlannedDistanceMetres: -1, CargoMassKilograms: double.NaN), language));
    }

    [Theory]
    [InlineData(OutputLanguage.German, -61L, "Lieferfrist seit 1 Stunde und 1 Minute überschritten.")]
    [InlineData(OutputLanguage.English, -61L, "Delivery deadline overdue by 1 hour and 1 minute.")]
    [InlineData(OutputLanguage.German, 0L, "Lieferfrist jetzt.")]
    [InlineData(OutputLanguage.English, 0L, "Delivery deadline now.")]
    public void Deadline_uses_game_minutes_and_distinguishes_due_now_from_late(OutputLanguage language, long minutes, string expected)
    {
        Assert.Contains(expected, Query(new JobTelemetry(true, RemainingDeliveryTimeMinutes: minutes), language));
    }

    [Fact]
    public void A_known_absolute_game_deadline_can_be_combined_with_game_time_only()
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0, GameTimeMinutes: 100,
            Job: new JobTelemetry(true, DeliveryGameTimeMinutes: 161));
        Assert.Contains("Lieferfrist in 1 Stunde und 1 Minute.",
            CommandHandler.Execute(HotkeyCommand.Job, snapshot, OutputLanguage.German).Text);
        Assert.Contains("Lieferfrist nicht verfügbar.", Query(snapshot.Job, OutputLanguage.German));
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Fracht 魚 🐟 (abgeschnitten).", "Ausgangsstadt nicht verfügbar.")]
    [InlineData(OutputLanguage.English, "Cargo 魚 🐟 (truncated).", "Source city unavailable.")]
    public void Unusual_truncated_names_are_bounded_cleaned_and_never_completed(
        OutputLanguage language, string cargo, string source)
    {
        var result = Query(new JobTelemetry(true, CargoName: new("魚\n\t🐟", true),
            SourceCity: new("\uFFFD"), DestinationCity: new(new string('Z', 200))), language);
        Assert.Contains(cargo, result);
        Assert.Contains(source, result);
        Assert.Contains(new string('Z', 128) + (language == OutputLanguage.English ? " (truncated)" : " (abgeschnitten)"), result);
        Assert.DoesNotContain(new string('Z', 129), result);
    }

    [Fact]
    public void Extreme_game_minutes_do_not_overflow_when_rendering_an_overdue_deadline()
    {
        var result = Query(new JobTelemetry(true, RemainingDeliveryTimeMinutes: long.MinValue), OutputLanguage.English);
        Assert.Contains("Delivery deadline overdue by ", result);
        Assert.DoesNotContain("-", result);
    }

    private static string Query(JobTelemetry? job, OutputLanguage language, UnitSystem units = UnitSystem.Metric) =>
        CommandHandler.Execute(HotkeyCommand.Job, new TelemetrySnapshot(TelemetryStatus.Live, 1, 0, Job: job), language, units).Text;
}
