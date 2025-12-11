using HaulCue.Core;

namespace HaulCue.Core.Tests;

public sealed class GameplayAnnouncementTests
{
    [Theory]
    [InlineData(GameplayEventType.JobStarted, "Auftrag angenommen.", "Job accepted.")]
    [InlineData(GameplayEventType.JobDelivered, "Auftrag abgeliefert.", "Job delivered.")]
    [InlineData(GameplayEventType.JobCancelled, "Auftrag abgebrochen.", "Job cancelled.")]
    [InlineData(GameplayEventType.JobFailed, "Auftrag fehlgeschlagen.", "Job failed.")]
    public void Real_job_events_have_exact_text_and_middle_priority(GameplayEventType type, string german, string english)
    {
        var source = new GameplayTelemetryEvent(1, type, 100);
        Assert.Equal(new Announcement(MessagePriority.ConnectionOrJob, german), GameplayAnnouncement.Format(source, OutputLanguage.German));
        Assert.Equal(new Announcement(MessagePriority.ConnectionOrJob, english), GameplayAnnouncement.Format(source, OutputLanguage.English));
    }

    [Theory]
    [InlineData(GameplayEventType.TrailerConnected, null, "Anhänger verbunden.", "Trailer connected.")]
    [InlineData(GameplayEventType.TrailerDisconnected, null, "Anhänger getrennt.", "Trailer disconnected.")]
    [InlineData(GameplayEventType.TrailerConnected, 0, "Anhänger 1 verbunden.", "Trailer 1 connected.")]
    [InlineData(GameplayEventType.TrailerDisconnected, 9, "Anhänger 10 getrennt.", "Trailer 10 disconnected.")]
    public void Trailer_events_only_name_a_known_index(GameplayEventType type, int? index, string german, string english)
    {
        var source = new GameplayTelemetryEvent(1, type, 100, TrailerIndex: index);
        Assert.Equal(new Announcement(MessagePriority.ConnectionOrJob, german), GameplayAnnouncement.Format(source, OutputLanguage.German));
        Assert.Equal(new Announcement(MessagePriority.ConnectionOrJob, english), GameplayAnnouncement.Format(source, OutputLanguage.English));
    }
}
