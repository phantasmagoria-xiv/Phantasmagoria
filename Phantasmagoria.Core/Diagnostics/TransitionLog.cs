namespace Phantasmagoria.Core.Diagnostics;

public sealed record TransitionEntry(DateTimeOffset At, string What, int LiveObjects);

public sealed class TransitionLog(int capacity, Func<DateTimeOffset> now)
{
    private readonly Queue<TransitionEntry> entries = new();

    public IReadOnlyCollection<TransitionEntry> Entries => entries;

    public void Record(string what, int liveObjects)
    {
        if (entries.Count == capacity)
        {
            entries.Dequeue();
        }

        entries.Enqueue(new TransitionEntry(now(), what, liveObjects));
    }
}
