using System.Collections.Immutable;

namespace Phantasmagoria.Core.Loading;

// Lets a freshly opened scene into the world a few objects a frame, so arriving never spends one frame making hundreds.
// Once all of it is in, later changes go straight through.
public sealed class Trickle<T>
{
    private int revealed;
    private ImmutableList<T>? source;
    private ImmutableList<T> shown = [];

    public bool IsFlowing { get; private set; }

    public void Restart() => (revealed, source, shown, IsFlowing) = (0, null, [], true);

    public ImmutableList<T> Next(ImmutableList<T> all, int perFrame)
    {
        if (!IsFlowing || revealed + perFrame >= all.Count)
        {
            IsFlowing = false;
            return all;
        }

        revealed += perFrame;
        if (shown.Count != revealed || !ReferenceEquals(all, source))
        {
            (source, shown) = (all, all.GetRange(0, revealed));
        }

        return shown;
    }
}
