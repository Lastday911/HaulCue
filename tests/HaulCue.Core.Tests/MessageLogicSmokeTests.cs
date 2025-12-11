using HaulCue.Core;

namespace HaulCue.Core.Tests;

public sealed class MessageLogicSmokeTests
{
    [Fact]
    public void Telemetry_and_command_inputs_produce_prioritized_messages()
    {
        var inputs = new[]
        {
            new MessageInput(MessageSource.Telemetry, "Fuel low"),
            new MessageInput(MessageSource.Command, "Speed 80"),
            new MessageInput(MessageSource.ConnectionOrJob, "Job delivered"),
            new MessageInput(MessageSource.Telemetry, "Fuel critical", IsCritical: true),
        };

        var messages = MessageLogic.Evaluate(inputs);

        Assert.Equal(
            new[] { "Fuel critical", "Speed 80", "Job delivered", "Fuel low" },
            messages.Select(message => message.Text));
    }
}
