using HaulCue.Core;

namespace HaulCue.Core.Tests;

public sealed class CommandSmokeTests
{
    [Fact]
    public void Hotkey_command_and_current_state_produce_a_message()
    {
        var current = new TelemetrySnapshot(TelemetryStatus.Live, 1, 80d / 3.6d);

        var message = CommandHandler.Execute(HotkeyCommand.Speed, current, OutputLanguage.German);

        Assert.Equal(new Announcement(MessagePriority.Manual,
            "80 Kilometer pro Stunde. Gang nicht verfügbar. Tempomat nicht verfügbar."), message);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Geschwindigkeit nicht verfügbar. Gang nicht verfügbar. Tempomat nicht verfügbar.")]
    [InlineData(OutputLanguage.English, "Speed unavailable. Gear unavailable. Cruise control unavailable.")]
    public void Valid_speed_command_reports_a_missing_value(
        OutputLanguage language,
        string expected)
    {
        var current = new TelemetrySnapshot(TelemetryStatus.Live, 1, null);

        var message = CommandHandler.Execute(HotkeyCommand.Speed, current, language);

        Assert.Equal(new Announcement(MessagePriority.Manual, expected), message);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Telemetrie nicht verfügbar.")]
    [InlineData(OutputLanguage.English, "Telemetry unavailable.")]
    public void Stale_telemetry_never_reads_old_values(
        OutputLanguage language,
        string expected)
    {
        var current = new TelemetrySnapshot(TelemetryStatus.Stale, 2, 80d / 3.6d);

        var message = CommandHandler.Execute(HotkeyCommand.Speed, current, language);

        Assert.Equal(new Announcement(MessagePriority.Manual, expected), message);
    }

    [Fact]
    public void Unsupported_command_is_rejected_even_when_telemetry_is_stale()
    {
        var current = new TelemetrySnapshot(TelemetryStatus.Stale, 2, 80d / 3.6d);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => CommandHandler.Execute(
                (HotkeyCommand)int.MaxValue,
                current,
                OutputLanguage.German));
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Spiel pausiert. 80 Kilometer pro Stunde. Gang nicht verfügbar. Tempomat nicht verfügbar.")]
    [InlineData(OutputLanguage.English, "Game paused. 80 kilometers per hour. Gear unavailable. Cruise control unavailable.")]
    public void Paused_telemetry_prefixes_the_last_valid_value(
        OutputLanguage language,
        string expected)
    {
        var current = new TelemetrySnapshot(TelemetryStatus.Paused, 2, 80d / 3.6d);

        var message = CommandHandler.Execute(HotkeyCommand.Speed, current, language);

        Assert.Equal(new Announcement(MessagePriority.Manual, expected), message);
    }
}
