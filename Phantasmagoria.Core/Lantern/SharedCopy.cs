using System.Security.Cryptography;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Lantern;

public enum Standing
{
    InStep,
    NeverPublished,
    UnpublishedChanges,
    NewerOnLantern,
}

public enum Arrival
{
    Keep,
    Adopt,
}

// What this plugin last took from, or gave to, Lantern for one stage.
public sealed record SharedCopy(Guid VenueId, long Revision, string Digest)
{
    public static string DigestOf(Scene scene) => Convert.ToHexString(SHA256.HashData(TableauWire.ToBytes(scene)));

    public static SharedCopy Of(Guid venueId, long revision, Scene scene) => new(venueId, revision, DigestOf(scene));

    public static bool HasLocalChanges(SharedCopy? copy, Guid venueId, Scene local) =>
        copy is not null && copy.VenueId == venueId ? DigestOf(local) != copy.Digest : !local.IsEmpty;

    // A member always sees what the host published. A host keeps unpublished work until they choose between the two.
    public static Arrival OnNewerRevision(bool mayPublish, bool hasLocalChanges) =>
        mayPublish && hasLocalChanges ? Arrival.Keep : Arrival.Adopt;

    public static Standing StandingOf(SharedCopy? copy, Guid venueId, long latestOnLantern, bool hasLocalChanges)
    {
        var known = copy is not null && copy.VenueId == venueId ? copy.Revision : 0;
        if (latestOnLantern > known)
        {
            return Standing.NewerOnLantern;
        }

        if (known == 0)
        {
            return Standing.NeverPublished;
        }

        return hasLocalChanges ? Standing.UnpublishedChanges : Standing.InStep;
    }
}
