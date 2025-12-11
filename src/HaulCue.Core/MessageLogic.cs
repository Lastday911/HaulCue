namespace HaulCue.Core;

public enum MessagePriority
{
    Critical,
    Manual,
    ConnectionOrJob,
    Automatic,
}

public enum HotkeyCommand
{
    Speed,
    StopSpeech,
    ShortStatus,
    FullStatus,
    Navigation,
    Job,
    Fuel,
    Damage,
    Vehicle,
    Trailers,
    Distance,
}

public sealed record Announcement(MessagePriority Priority, string Text);

public enum MessageSource
{
    Telemetry,
    Command,
    ConnectionOrJob,
}

public sealed record MessageInput(MessageSource Source, string Text, bool IsCritical = false);

public static class MessageLogic
{
    public static IReadOnlyList<Announcement> Evaluate(IEnumerable<MessageInput> inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);

        return inputs
            .Select(input => new Announcement(GetPriority(input), input.Text))
            .OrderBy(message => message.Priority)
            .ToArray();
    }

    private static MessagePriority GetPriority(MessageInput input)
    {
        if (input.IsCritical)
        {
            return MessagePriority.Critical;
        }

        return input.Source switch
        {
            MessageSource.Command => MessagePriority.Manual,
            MessageSource.ConnectionOrJob => MessagePriority.ConnectionOrJob,
            MessageSource.Telemetry => MessagePriority.Automatic,
            _ => throw new ArgumentOutOfRangeException(nameof(input), input.Source, "Unsupported message source."),
        };
    }
}
