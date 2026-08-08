namespace Phantasmagoria.Core.Furnishings;

public enum FurnishingKind
{
    Indoor,
    Outdoor,

    // A model from the game's own zones, named by its path rather than a housing key.
    Scenery,

    // A flat picture from the group's library, named by its digest and drawn on a plain panel.
    Poster,

    // A group's own model, uploaded by a host and named by its digest. Its picture paints it.
    Model,

    // Words drawn in one of the game's fonts on a plain panel, sized to fit them.
    Text,
}
