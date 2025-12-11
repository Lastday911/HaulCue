using HaulCue.Core;

namespace HaulCue.App;

internal sealed class MessageHistory(IOutputGuard guard)
{
    private readonly object gate = new();
    private readonly Queue<string> messages = new();
    private long generation = (guard as IContinuouslyMonitoredOutputGuard)?.SuppressionGeneration ?? 0;

    public void Add(string text)
    {
        lock (gate)
        {
            if (!CheckAccess()) return;
            if (messages.Count == 100) messages.Dequeue();
            messages.Enqueue(text.Length <= 4000 ? text : text[..4000] + "…");
        }
    }

    public string Read()
    {
        lock (gate) return CheckAccess() ? string.Join(Environment.NewLine + Environment.NewLine, messages) : "";
    }

    private bool CheckAccess()
    {
        var allowed = guard.IsOutputAllowed;
        var current = (guard as IContinuouslyMonitoredOutputGuard)?.SuppressionGeneration ?? 0;
        if (!allowed || current != generation) messages.Clear();
        generation = current;
        return allowed;
    }
}

internal sealed class WrittenSpeechBackend(ISpeechBackend speech, MessageHistory history) : ISpeechBackend
{
    public void EnsureAvailable() => speech.EnsureAvailable();
    public void CancelSpeech() => speech.CancelSpeech();
    public ValueTask SpeakAsync(string text, MessagePriority priority, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        history.Add(text);
        return speech.SpeakAsync(text, priority, cancellationToken);
    }
}
