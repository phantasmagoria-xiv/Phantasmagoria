using System.Collections.Concurrent;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Lantern;

// Which digests a scene places to ask Lantern about, so the workshop items behind them show as their newest on any stage:
// none a shelf already holds, and each at most once in a while, whether or not anything was found for it.
public sealed class NewestAsked
{
    public const int MostAtOnce = 200;

    public static readonly TimeSpan AskAgainAfter = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<string, DateTimeOffset> asked = new();

    public IReadOnlyList<string> ToAsk(IEnumerable<string> placed, Func<string, bool> onAShelf, DateTimeOffset now)
    {
        var due = placed
            .Where(digest => PictureDigest.IsOne(digest) && !onAShelf(digest) && (!asked.TryGetValue(digest, out var at) || now - at >= AskAgainAfter))
            .Distinct()
            .Take(MostAtOnce)
            .ToList();
        foreach (var digest in due)
        {
            asked[digest] = now;
        }

        return due;
    }

    // Asked again on the next look, after Lantern could not be reached.
    public void Forget(IEnumerable<string> digests)
    {
        foreach (var digest in digests)
        {
            asked.TryRemove(digest, out _);
        }
    }
}
