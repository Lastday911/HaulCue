namespace HaulCue.Core.Tests;

public sealed class RegisteredQueryTests
{
    [Theory]
    [InlineData(OutputLanguage.German)]
    [InlineData(OutputLanguage.English)]
    public void Every_registered_query_has_a_domain_answer(OutputLanguage language)
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 20);
        Assert.Equal(10, HotkeyConfiguration.Definitions.Count);
        foreach (var definition in HotkeyConfiguration.Definitions)
        {
            var result = CommandHandler.Execute(definition.Command, snapshot, language);
            Assert.False(string.IsNullOrWhiteSpace(result.Text));
            Assert.DoesNotContain(language == OutputLanguage.German ? "noch nicht implementiert" : "not implemented yet", result.Text);
            Assert.Equal(MessagePriority.Manual, result.Priority);
            foreach (var status in new[] { TelemetryStatus.Stale, TelemetryStatus.Disconnected, TelemetryStatus.Failed, TelemetryStatus.Incompatible })
                Assert.Equal(language == OutputLanguage.German ? "Telemetrie nicht verfügbar." : "Telemetry unavailable.",
                    CommandHandler.Execute(definition.Command, snapshot with { Status = status }, language).Text);
        }
    }
}
