using System.Numerics;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Lantern;

public sealed record AnchorSpend(int Furnishings, int Lights, int Effects, int Zones);

// A Projection Anchor as Lantern describes it. Its id is the id of the venue it is stored as.
public sealed record AnchorView(
    Guid Id,
    Guid TroupeId,
    string TroupeName,
    string Name,
    int WorldId,
    int TerritoryType,
    int Instance,
    float[] Anchor,
    string Shape,
    string Size,
    int Rotation,
    string Visibility,
    bool Personal = false,
    string? Review = null,
    string? ReviewNote = null,
    long? ExpiresAtMs = null,
    bool Lapsed = false,
    bool LivePublic = false,
    bool HoldsAdult = false,
    string? SetBy = null,
    AnchorSpend? Budget = null,
    string Listing = "")
{
    public const string Troupe = "troupe";
    public const string Public = "public";

    public bool IsPublic => Visibility == Public;

    public AnchorFootprint? Footprint =>
        Enum.TryParse<AnchorShape>(Shape, ignoreCase: true, out var shape) && Enum.TryParse<AnchorSize>(Size, ignoreCase: true, out var size)
            ? AnchorFootprint.Of(shape, size, Rotation)
            : null;

    public Vector3? Position => Anchor is [var x, var y, var z] && float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z) ? new Vector3(x, y, z) : null;

    // Null for an anchor this plugin version can't place, as one of a shape it doesn't know.
    public SiteAnchor? Site =>
        Footprint is { } footprint && Position is { } position && WorldId > 0 && TerritoryType > 0 && Instance >= 0
            ? new SiteAnchor(Id, (uint)WorldId, (uint)TerritoryType, Instance, position, footprint)
            : null;

    public static string NameOf(AnchorShape shape) => shape.ToString().ToLowerInvariant();

    public static string NameOf(AnchorSize size) => size.ToString().ToLowerInvariant();
}

public sealed record AnchorSighting(string Access, AnchorView Anchor)
{
    public bool IsOpenToThePublic => Access == "public";
}

public sealed record SlotCount(int Slots, int Used)
{
    public int Free => Math.Max(Slots - Used, 0);
}

public sealed record SlotCounts(SlotCount Large, SlotCount Medium, SlotCount Small)
{
    public SlotCount Of(AnchorSize size) => size switch
    {
        AnchorSize.Large => Large,
        AnchorSize.Medium => Medium,
        _ => Small,
    };

    // A free slot of this size or a larger one.
    public bool CanTake(AnchorSize size) => Enum.GetValues<AnchorSize>().Any(slot => slot >= size && Of(slot).Free > 0);
}

public sealed record AnchorSlotUse(SlotCounts PublicGroup, SlotCounts PublicYours, SlotCounts GroupOnly);

public sealed record GroupAnchors(IReadOnlyList<AnchorView> Anchors, AnchorSlotUse Slots, string YourRole, bool NeedsReview = true);

// What the plugin says when setting an anchor down or moving it: where it stands, read from the game.
public sealed record AnchorGround(int WorldId, int TerritoryType, int TerritoryUse, int Instance, float[] Anchor);
