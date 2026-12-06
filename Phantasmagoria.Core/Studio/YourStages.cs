using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Studio;

// One stage the player can build on or look after: a house one of their groups registered, or one of its Projection Anchors.
public sealed record StageEntry
{
    private StageEntry(TroupeMembership group, ListedVenue? house, AnchorView? anchor)
    {
        Group = group;
        House = house;
        Anchor = anchor;
    }

    public static StageEntry Of(TroupeMembership group, ListedVenue house) => new(group, house, null);

    public static StageEntry Of(TroupeMembership group, AnchorView anchor) => new(group, null, anchor);

    public TroupeMembership Group { get; }

    public ListedVenue? House { get; }

    public AnchorView? Anchor { get; }

    public Guid Id => Anchor?.Id ?? House!.Id;

    public string Name => Anchor?.Name ?? House!.Name;

    public bool IsAnchor => Anchor is not null;

    public int WorldId => Anchor?.WorldId ?? House!.House.WorldId;

    public int TerritoryType => Anchor?.TerritoryType ?? House!.House.TerritoryType;

    public bool IsPublic => Anchor?.IsPublic ?? House!.Public;

    // Lantern lets a group's owners, moderators and projectionists change its stages. Its members only see them.
    public bool Manages => Group.MayRegisterVenues;

    // The player's own house group, shared with their pairs. Lantern never lists its stages in the directory.
    public bool IsPersonal => Group.Personal;
}

// One group's stages, or the player's own under Yours. Asked is false until Lantern has answered for the group.
public sealed record StageSection(string Title, TroupeMembership Group, IReadOnlyList<StageEntry> Stages, bool Asked)
{
    public const string Yours = "Yours";
}

// Where the game's map puts a stage: its territory and the spot, in the thousandths of a yalm a map link carries.
public readonly record struct StageMapPoint(uint TerritoryType, int RawX, int RawZ)
{
    public static int Raw(float yalms) => (int)MathF.Round(yalms * 1000f);
}

public static class YourStages
{
    // The player's own first, then each group by name. Within each, houses before anchors, each by name.
    public static IReadOnlyList<StageSection> Sections(
        Me? me,
        IReadOnlyDictionary<Guid, IReadOnlyList<ListedVenue>> houses,
        IReadOnlyDictionary<Guid, GroupAnchors> anchors)
    {
        if (me is null)
        {
            return [];
        }

        return me.Troupes
            .OrderBy(group => group.IsOwnHouse ? 0 : 1)
            .ThenBy(group => group.Name, NaturalOrder.Instance)
            .Select(group =>
            {
                var heldHouses = houses.GetValueOrDefault(group.TroupeId);
                var heldAnchors = anchors.GetValueOrDefault(group.TroupeId)?.Anchors;
                IReadOnlyList<StageEntry> stages =
                [
                    .. (heldHouses ?? []).OrderBy(house => house.Name, NaturalOrder.Instance).Select(house => StageEntry.Of(group, house)),
                    .. (heldAnchors ?? []).OrderBy(anchor => anchor.Name, NaturalOrder.Instance).Select(anchor => StageEntry.Of(group, anchor)),
                ];
                return new StageSection(group.IsOwnHouse ? StageSection.Yours : group.Name, group, stages, heldHouses is not null && heldAnchors is not null);
            })
            .ToList();
    }

    public static StageEntry? Find(IReadOnlyList<StageSection> sections, Guid id) =>
        sections.SelectMany(section => section.Stages).FirstOrDefault(entry => entry.Id == id);

    // An anchor where it stands. A house in the middle of its plot. Null for a plot this version doesn't know.
    public static StageMapPoint? MapPoint(StageEntry entry)
    {
        if (entry.Anchor is { Position: { } position } anchor)
        {
            return anchor.TerritoryType > 0 ? new StageMapPoint((uint)anchor.TerritoryType, StageMapPoint.Raw(position.X), StageMapPoint.Raw(position.Z)) : null;
        }

        if (entry.House is { House: var house } && house.TerritoryType > 0 && PlotLand.Of((uint)house.TerritoryType, house.Plot) is { } land)
        {
            return new StageMapPoint((uint)house.TerritoryType, StageMapPoint.Raw(land.Middle.X), StageMapPoint.Raw(land.Middle.Y));
        }

        return null;
    }

    // Whether the territory is a housing district, whose copies are its wards.
    public static bool IsAHousingDistrict(int territoryType) => territoryType > 0 && PlotLand.Of((uint)territoryType, 0) is not null;
}
