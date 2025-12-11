namespace HaulCue.Core;

public static class GameplayAnnouncement
{
    // Snapshot changes are deliberately not an input: only SDK events establish these facts.
    public static Announcement? Format(GameplayTelemetryEvent source, OutputLanguage language)
    {
        var english = language == OutputLanguage.English;
        var trailer = english ? "Trailer" : "Anhänger";
        if (source.TrailerIndex is >= 0 and < 10)
            trailer += " " + (source.TrailerIndex.Value + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var text = source.Type switch
        {
            GameplayEventType.JobStarted => english ? "Job accepted." : "Auftrag angenommen.",
            GameplayEventType.JobDelivered => english ? "Job delivered." : "Auftrag abgeliefert.",
            GameplayEventType.JobCancelled => english ? "Job cancelled." : "Auftrag abgebrochen.",
            GameplayEventType.JobFailed => english ? "Job failed." : "Auftrag fehlgeschlagen.",
            GameplayEventType.TrailerConnected => trailer + (english ? " connected." : " verbunden."),
            GameplayEventType.TrailerDisconnected => trailer + (english ? " disconnected." : " getrennt."),
            _ => null,
        };
        return text is null ? null : new Announcement(MessagePriority.ConnectionOrJob, text);
    }
}
