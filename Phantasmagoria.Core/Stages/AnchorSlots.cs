namespace Phantasmagoria.Core.Stages;

// How many Projection Anchors of each size may stand at once. A free larger slot may hold a smaller anchor, never the
// other way round.
public readonly record struct AnchorSlots(int Large, int Medium, int Small)
{
    // Public anchors of a person's own group, of any other group, and of one person across every group together.
    public static readonly AnchorSlots PersonalGroupPublic = new(1, 1, 2);
    public static readonly AnchorSlots GroupPublic = new(2, 3, 5);
    public static readonly AnchorSlots PersonPublic = new(2, 3, 5);

    // Anchors shown only to the group.
    public static readonly AnchorSlots GroupOnly = new(3, 5, 10);

    public int Of(AnchorSize size) => size switch
    {
        AnchorSize.Large => Large,
        AnchorSize.Medium => Medium,
        _ => Small,
    };

    public int Total => Large + Medium + Small;

    // Every anchor of a size or larger needs a slot of that size or larger, counted from the largest down.
    public bool Hold(IEnumerable<AnchorSize> anchors)
    {
        var sizes = anchors.ToList();
        var large = sizes.Count(size => size == AnchorSize.Large);
        var medium = sizes.Count(size => size == AnchorSize.Medium);
        return large <= Large && large + medium <= Large + Medium && sizes.Count <= Total;
    }

    public bool HoldOneMore(IEnumerable<AnchorSize> held, AnchorSize more) => Hold(held.Append(more));

    // Each anchor takes the smallest free slot it fits, largest anchors first.
    public SlotUse Use(IEnumerable<AnchorSize> anchors)
    {
        var free = new Dictionary<AnchorSize, int> { [AnchorSize.Large] = Large, [AnchorSize.Medium] = Medium, [AnchorSize.Small] = Small };
        var used = new Dictionary<AnchorSize, int> { [AnchorSize.Large] = 0, [AnchorSize.Medium] = 0, [AnchorSize.Small] = 0 };
        var unplaced = 0;
        foreach (var anchor in anchors.OrderByDescending(size => size))
        {
            var slot = Enum.GetValues<AnchorSize>().Where(size => size >= anchor && free[size] > 0).Cast<AnchorSize?>().FirstOrDefault();
            if (slot is { } taken)
            {
                free[taken]--;
                used[taken]++;
            }
            else
            {
                unplaced++;
            }
        }

        return new SlotUse(this, used[AnchorSize.Large], used[AnchorSize.Medium], used[AnchorSize.Small], unplaced);
    }
}

// Which slots a group's or a person's anchors fill. Unplaced counts anchors past every slot, as after the slots were lowered.
public readonly record struct SlotUse(AnchorSlots Slots, int LargeUsed, int MediumUsed, int SmallUsed, int Unplaced = 0)
{
    public int Used(AnchorSize size) => size switch
    {
        AnchorSize.Large => LargeUsed,
        AnchorSize.Medium => MediumUsed,
        _ => SmallUsed,
    };

    public int Free(AnchorSize size) => Math.Max(Slots.Of(size) - Used(size), 0);

    // A free slot of this size or any larger one.
    public bool CanTake(AnchorSize size)
    {
        var use = this;
        return Unplaced == 0 && Enum.GetValues<AnchorSize>().Any(slot => slot >= size && use.Free(slot) > 0);
    }
}
