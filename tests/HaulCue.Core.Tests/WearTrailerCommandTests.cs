namespace HaulCue.Core.Tests;

public sealed class WearTrailerCommandTests
{
    [Theory]
    [InlineData(OutputLanguage.German, "LKW-Verschleiß. Motor 12 Prozent. Getriebe 5 Prozent. Kabine 0 Prozent. Fahrgestell 25 Prozent. Räder 50 Prozent.")]
    [InlineData(OutputLanguage.English, "Truck wear. Engine 12 percent. Transmission 5 percent. Cabin 0 percent. Chassis 25 percent. Wheels 50 percent.")]
    public void Truck_query_names_all_five_components_without_inventing_total_damage(OutputLanguage language, string expected)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0, Wear: new(.12, .05, 0, .25, .5));
        Assert.Equal(new Announcement(MessagePriority.Manual, expected), CommandHandler.Execute(HotkeyCommand.Damage, snapshot, language));
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.Damage, snapshot, language, UnitSystem.Imperial).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "LKW-Verschleiß. Motor nicht verfügbar. Getriebe nicht verfügbar. Kabine nicht verfügbar. Fahrgestell nicht verfügbar. Räder nicht verfügbar.")]
    [InlineData(OutputLanguage.English, "Truck wear. Engine unavailable. Transmission unavailable. Cabin unavailable. Chassis unavailable. Wheels unavailable.")]
    public void Missing_and_invalid_wear_is_not_reported_as_zero(OutputLanguage language, string expected)
    {
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.Damage,
            new TelemetrySnapshot(TelemetryStatus.Live, 1, 0), language).Text);
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.Damage,
            new TelemetrySnapshot(TelemetryStatus.Live, 1, 0, Wear: new(double.NaN, double.PositiveInfinity, -1, 1.01, null)), language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German,
        "Anhänger 1. Verbunden. Aufbauverschleiß 10 Prozent. Fahrgestellverschleiß 20 Prozent. Radverschleiß 30 Prozent. Frachtschaden 40 Prozent. Anhänger 3. Nicht verbunden. Aufbauverschleiß 1 Prozent. Fahrgestellverschleiß 2 Prozent. Radverschleiß 3 Prozent. Frachtschaden 4 Prozent. Frachtschaden des Auftrags 50 Prozent.")]
    [InlineData(OutputLanguage.English,
        "Trailer 1. Attached. Body wear 10 percent. Chassis wear 20 percent. Wheel wear 30 percent. Cargo damage 40 percent. Trailer 3. Not attached. Body wear 1 percent. Chassis wear 2 percent. Wheel wear 3 percent. Cargo damage 4 percent. Job cargo damage 50 percent.")]
    public void Trailers_keep_sdk_identity_order_and_never_merge_wear_with_cargo(OutputLanguage language, string expected)
    {
        TrailerTelemetry[] trailers = [new(2, false, .01, .02, .03, .04), new(0, true, .1, .2, .3, .4)];
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
            Job: new(true, CargoDamageRatio: .5), Trailers: trailers);
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.Trailers, snapshot, language).Text);
        Assert.Equal(2, trailers[0].Index);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Anhängerdaten nicht verfügbar. Frachtschaden des Auftrags nicht verfügbar.",
        "Keine Anhänger gemeldet. Frachtschaden des Auftrags nicht verfügbar.")]
    [InlineData(OutputLanguage.English, "Trailer data unavailable. Job cargo damage unavailable.",
        "No trailers reported. Job cargo damage unavailable.")]
    public void Unknown_trailers_are_distinct_from_an_explicitly_empty_list(OutputLanguage language, string unknown, string empty)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0, Job: new(false, CargoDamageRatio: .9));
        Assert.Equal(unknown, CommandHandler.Execute(HotkeyCommand.Trailers, snapshot, language).Text);
        Assert.Equal(empty, CommandHandler.Execute(HotkeyCommand.Trailers, snapshot with { Trailers = [] }, language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German,
        "Anhänger 10. Verbindung nicht verfügbar. Aufbauverschleiß nicht verfügbar. Fahrgestellverschleiß nicht verfügbar. Radverschleiß nicht verfügbar. Frachtschaden nicht verfügbar. Frachtschaden des Auftrags nicht verfügbar.")]
    [InlineData(OutputLanguage.English,
        "Trailer 10. Attachment unavailable. Body wear unavailable. Chassis wear unavailable. Wheel wear unavailable. Cargo damage unavailable. Job cargo damage unavailable.")]
    public void Partial_trailer_values_and_unknown_job_never_reuse_stale_cargo_damage(OutputLanguage language, string expected)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0, Job: new(null, CargoDamageRatio: .9),
            Trailers: [new(9, BodyWearRatio: double.NaN, ChassisWearRatio: -1, WheelsWearRatio: 2, CargoDamageRatio: double.PositiveInfinity)]);
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.Trailers, snapshot, language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German)]
    [InlineData(OutputLanguage.English)]
    public void All_ten_reported_trailers_are_spoken_in_stable_order(OutputLanguage language)
    {
        var trailers = Enumerable.Range(0, 10).Reverse().Select(index => new TrailerTelemetry(index, true, 0, 0, 0, 0)).ToArray();
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 0, Trailers: trailers);
        var expected = string.Join(" ", Enumerable.Range(1, 10).Select(number => language == OutputLanguage.German
            ? $"Anhänger {number}. Verbunden. Aufbauverschleiß 0 Prozent. Fahrgestellverschleiß 0 Prozent. Radverschleiß 0 Prozent. Frachtschaden 0 Prozent."
            : $"Trailer {number}. Attached. Body wear 0 percent. Chassis wear 0 percent. Wheel wear 0 percent. Cargo damage 0 percent."))
            + (language == OutputLanguage.German ? " Frachtschaden des Auftrags nicht verfügbar." : " Job cargo damage unavailable.");
        Assert.Equal(expected, CommandHandler.Execute(HotkeyCommand.Trailers, snapshot, language).Text);
    }
}
