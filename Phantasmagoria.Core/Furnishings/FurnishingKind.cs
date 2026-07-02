namespace Phantasmagoria.Core.Furnishings;

public enum FurnishingKind
{
    Indoor,
    Outdoor,

    // A model from the game's own zones, named by its path rather than a housing key.
    Scenery,

    // A flat picture from the group's library, named by its digest and drawn on a plain panel.
    Poster,
}
