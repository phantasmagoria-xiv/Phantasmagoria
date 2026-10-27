using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Core.Studio;

public enum LayerOrigin
{
    Game,
    Borrowed,
    Own,
}

public readonly record struct LayerFrom(LayerOrigin Origin, LookSource? Source = null);

// Where each layer on the desk came from. The scene keeps one source for the whole look. A layer taken from another
// weather is remembered here while the studio is open. Both are checked against what the desk holds every time, so
// a layer edited since it was taken reads as the host's own, and an undo needs nothing put right.
public sealed class LayerSources
{
    private readonly Dictionary<LookLayer, LookSource> mixedIn = [];

    public void MixIn(LookLayer layer, LookSource source) => mixedIn[layer] = source;

    public void Forget(LookLayer layer) => mixedIn.Remove(layer);

    public void ForgetAll() => mixedIn.Clear();

    public LookSource? SourceOf(EnvironmentOverride look, LookLayer layer) =>
        mixedIn.TryGetValue(layer, out var source) ? source : look.Source;

    public LayerFrom From(EnvironmentOverride look, LookLayer layer, Func<LookSource, EnvironmentOverride?> sample)
    {
        if (!LookLayers.Has(look, layer))
        {
            return new LayerFrom(LayerOrigin.Game);
        }

        return SourceOf(look, layer) is { } source && sample(source) is { } sampled && LookLayers.Same(look, sampled, layer)
            ? new LayerFrom(LayerOrigin.Borrowed, source)
            : new LayerFrom(LayerOrigin.Own);
    }

    // The look at another hour: every layer still as it was borrowed is sampled again at that hour, and the host's
    // own layers stay as they are.
    public EnvironmentOverride AtHour(EnvironmentOverride look, float hour, Func<LookSource, EnvironmentOverride?> sample)
    {
        var retimed = look;
        foreach (var layer in LookLayers.All)
        {
            if (From(look, layer, sample) is not { Origin: LayerOrigin.Borrowed, Source: { } source } || sample(source with { Hour = hour }) is not { } later)
            {
                continue;
            }

            retimed = LookLayers.Take(retimed, later, layer);
            if (mixedIn.ContainsKey(layer))
            {
                mixedIn[layer] = source with { Hour = hour };
            }
        }

        return look.Source is { } whole ? retimed with { Source = whole with { Hour = hour } } : retimed;
    }
}
