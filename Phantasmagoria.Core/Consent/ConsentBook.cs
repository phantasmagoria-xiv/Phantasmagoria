using System.Collections.Immutable;

namespace Phantasmagoria.Core.Consent;

public enum Joining
{
    Ask,
    Always,
    Never,
}

// The player's standing choices. They are kept on this computer and never sent to Lantern.
public sealed record ConsentBook(Grants Grants, ImmutableDictionary<Guid, Joining> Troupes)
{
    public static readonly ConsentBook Empty = new(Grants.Everything, ImmutableDictionary<Guid, Joining>.Empty);

    public Joining JoiningOf(Guid troupeId, bool isOwnedByThePlayer) =>
        Troupes.TryGetValue(troupeId, out var chosen) ? chosen : isOwnedByThePlayer ? Joining.Always : Joining.Ask;

    public ConsentBook With(Guid troupeId, Joining joining) => this with { Troupes = Troupes.SetItem(troupeId, joining) };
}
