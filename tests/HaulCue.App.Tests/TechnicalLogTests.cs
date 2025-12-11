using HaulCue.Core;

namespace HaulCue.App.Tests;

public sealed class TechnicalLogTests
{
    [Fact]
    public void Normal_logs_keep_failure_codes_and_gap_boundaries_but_not_driving_values()
    {
        var directory = Path.Combine(Path.GetTempPath(), "HaulCue-log-gap-" + Guid.NewGuid());
        try
        {
            using (var log = new TechnicalLog(directory))
            {
                log.Observe(new(new(TelemetryStatus.Live, 7, 12.345), HaulCue.Telemetry.TelemetryUpdateKind.Baseline,
                    HaulCue.Telemetry.TelemetryBaselineReason.DataGap));
                log.Observe(new(new(TelemetryStatus.Live, 8, 12.345)));
                log.WriteFailure(new(HaulCue.Telemetry.TelemetryConnectionFailure.Backend(errorCode: 5),
                    ConfiguredLanguage.German, DateTimeOffset.UtcNow));
            }
            var lines = File.ReadAllLines(Path.Combine(directory, "plugin-failures.jsonl"));
            Assert.Equal(2, lines.Length);
            Assert.DoesNotContain("12.345", string.Join("\n", lines));
            using var baseline = System.Text.Json.JsonDocument.Parse(lines[0]);
            Assert.Equal(3, baseline.RootElement.GetProperty("Baseline").GetInt32());
            Assert.Equal(7, baseline.RootElement.GetProperty("Revision").GetInt64());
            using var failure = System.Text.Json.JsonDocument.Parse(lines[1]);
            Assert.Equal(5, failure.RootElement.GetProperty("ErrorCode").GetInt32());
            Assert.Equal(BuildIdentity.Version, failure.RootElement.GetProperty("Build").GetString());
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void A_screen_reader_outage_is_logged_with_its_numeric_code_and_its_end()
    {
        var directory = Path.Combine(Path.GetTempPath(), "HaulCue-log-speech-" + Guid.NewGuid());
        try
        {
            using (var log = new TechnicalLog(directory))
            {
                log.Write(TechnicalEvent.SpeechUnavailable, errorCode: 1722);
                log.Write(TechnicalEvent.SpeechRestored);
            }
            var lines = File.ReadAllLines(Path.Combine(directory, "plugin-failures.jsonl"));
            using var unavailable = System.Text.Json.JsonDocument.Parse(lines[0]);
            Assert.Equal(8, unavailable.RootElement.GetProperty("Event").GetInt32());
            Assert.Equal(1722, unavailable.RootElement.GetProperty("ErrorCode").GetInt32());
            using var restored = System.Text.Json.JsonDocument.Parse(lines[1]);
            Assert.Equal(9, restored.RootElement.GetProperty("Event").GetInt32());
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void Existing_log_event_numbers_do_not_change()
    {
        // Logs written by earlier builds store these numbers.
        Assert.Equal(
            [0, 1, 2, 3, 4, 5, 6, 7],
            new[]
            {
                TechnicalEvent.Started, TechnicalEvent.Stopped, TechnicalEvent.Connection,
                TechnicalEvent.PluginFailure, TechnicalEvent.ApplicationFailure, TechnicalEvent.RecordingStarted,
                TechnicalEvent.RecordingStopped, TechnicalEvent.TelemetryBaseline,
            }.Select(kind => (int)kind));
    }

    [Fact]
    public void Startup_log_identifies_the_compiled_build()
    {
        var directory = Path.Combine(Path.GetTempPath(), "HaulCue-log-build-" + Guid.NewGuid());
        try
        {
            using (var log = new TechnicalLog(directory)) log.Write(TechnicalEvent.Started);
            using var entry = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "plugin-failures.jsonl")));
            Assert.Equal(BuildIdentity.Version, entry.RootElement.GetProperty("Build").GetString());
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void Technical_log_rolls_five_bounded_files_without_snapshot_or_exception_text()
    {
        var directory = Path.Combine(Path.GetTempPath(), "HaulCue-logs-" + Guid.NewGuid());
        try
        {
            using (var log = new TechnicalLog(directory, maximumBytes: 512))
                for (var i = 0; i < 100; i++) log.Write(TechnicalEvent.Connection, TelemetryStatus.Live);
            var files = Directory.GetFiles(directory);
            Assert.Equal(5, files.Length);
            Assert.All(files, file => Assert.InRange(new FileInfo(file).Length, 1, 512));
            Assert.All(files, file => Assert.DoesNotContain("Speed", File.ReadAllText(file)));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
