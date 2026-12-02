using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// A Projection Anchor makes a stage of a patch of the open world: set down where the player stands, in one of a few shapes
// and sizes, for one of their groups. Its outline is drawn in the world while it is being set down and while its stage is
// open here. What stands outside the outline is never shown, nothing on it is solid, and it keeps clear of aetherytes,
// shards and the NPCs who serve players.
internal sealed class AnchorEditor(Workbench bench, ProjectionAnchors anchors, LanternLink lantern, LiveStateController liveState)
{
    private const int NameLength = 48;

    private readonly HashSet<Guid> groupsAsked = [];
    private Guid? troupeId;
    private string name = string.Empty;
    private AnchorShape shape = AnchorShape.Circle;
    private AnchorSize size = AnchorSize.Small;
    private int rotation;
    private bool showsToEveryone;
    private bool isSettingDown;
    private (AnchorShape Shape, AnchorSize Size)? reshaping;

    public bool Applies => liveState.Location.TakesAnchors;

    // The footprint being set down, drawn where the player stands until it is.
    public (AnchorFootprint Footprint, Vector3 At)? Draft =>
        isSettingDown && bench.Stage is null && bench.PlayerPosition is { } feet && AnchorFootprint.Of(shape, size, shape == AnchorShape.Circle ? 0 : rotation) is { } footprint
            ? (footprint, feet)
            : null;

    // The active anchor's footprint as it would be resized, drawn over its outline until the change is made.
    public SiteAnchor? Reshaped => reshaping is { } chosen && bench.Site is { } site ? site with { Footprint = site.Footprint.Resized(chosen.Shape, chosen.Size) } : null;

    // The anchor being resized or moved here, whose marker steps aside meanwhile.
    public Guid? WorkingOn => reshaping is not null || anchors.Lantern.IsBusy ? bench.Site?.Id : null;

    // Where the panels would be, in the open world with no stage underfoot.
    public void DrawSetDown()
    {
        Kit.MutedWrapped("A Projection Anchor makes a stage for one of your groups where you stand, in the open world or on a housing street. Build inside its outline.");
        if (WhyNotAtAll() is { } whyNot)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, whyNot, Palette.Muted);
            isSettingDown = false;
            return;
        }

        if (!isSettingDown)
        {
            if (Kit.IconTextButton(FontAwesomeIcon.MapMarkerAlt, "Set down a Projection Anchor", "Choose its group, shape and size. Its outline shows around you while you choose.", colour: Palette.Base, fill: Palette.Accent))
            {
                isSettingDown = true;
            }

            return;
        }

        var groups = GroupsThatMaySetDown();
        if (troupeId is not { } chosen || groups.All(group => group.TroupeId != chosen))
        {
            troupeId = chosen = groups[0].TroupeId;
        }

        AskForTheGroup(chosen);
        using (var grid = new PropertyGrid("set-down"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Group", "The group whose stage this is. Its owners and projectionists can build on it.");
                using (var picker = ImRaii.Combo("##group", groups.First(group => group.TroupeId == chosen).Name))
                {
                    if (picker)
                    {
                        foreach (var group in groups)
                        {
                            if (ImGui.Selectable(group.Name, group.TroupeId == chosen))
                            {
                                troupeId = group.TroupeId;
                            }
                        }
                    }
                }

                PropertyGrid.Row("Name", "Shown on the Playbill.");
                ImGui.InputTextWithHint("##name", "Stage name", ref name, NameLength);
                DrawShapeAndSize(ref shape, ref size, "set-down");
                if (shape != AnchorShape.Circle)
                {
                    PropertyGrid.Row("Facing", "Turns in 15° steps.");
                    DrawTurn(ref rotation);
                }

                PropertyGrid.Row("Shown to", "Your group only, or everyone who has the plugin. Public anchors are looked at before they are listed, and stand at least 50 yalms apart.");
                if (ImGui.RadioButton("My group", !showsToEveryone))
                {
                    showsToEveryone = false;
                }

                ImGui.SameLine();
                if (ImGui.RadioButton("Everyone", showsToEveryone))
                {
                    showsToEveryone = true;
                }
            }
        }

        var footprint = AnchorFootprint.Of(shape, size, shape == AnchorShape.Circle ? 0 : rotation)!.Value;
        Kit.MutedWrapped($"{Describe(footprint)}. It holds {Holds(footprint.Size)}. The look fades in over its last {footprint.Fade:0} yalms.");
        var whyNotHere = WhyNotHere(footprint, bench.PlayerPosition, null) ?? WhyNoSlot(chosen, size, showsToEveryone) ?? (string.IsNullOrWhiteSpace(name) ? "Give it a name first." : null);
        if (Kit.IconTextButton(FontAwesomeIcon.Check, "Set it down here", null, whyNotHere ?? WhyBusy(), colour: Palette.Base, fill: Palette.Accent)
            && Ground(bench.PlayerPosition) is { } ground)
        {
            anchors.Lantern.SetDown(chosen, name.Trim(), ground, footprint, showsToEveryone ? AnchorView.Public : AnchorView.Troupe);
            isSettingDown = false;
            name = string.Empty;
        }

        ImGui.SameLine();
        if (Kit.Button("Cancel"))
        {
            isSettingDown = false;
        }

        DrawWhatLanternSaid();
    }

    // In the Inspector, with the stage of an anchor open.
    public void DrawManage()
    {
        if (bench.Site is not { } site)
        {
            return;
        }

        var view = anchors.Lantern.SightingOf(site.Id)?.Anchor;
        Kit.MutedWrapped($"{Describe(site.Footprint)}, holding {Holds(site.Footprint.Size)}. The look fades in over its last {site.Footprint.Fade:0} yalms inside the outline.");
        if (view is not null)
        {
            Kit.Muted(view.IsPublic ? $"Shown to everyone{ReviewOf(view)}." : $"Shown to {view.TroupeName} only.");
            if (view.ExpiresAtMs is { } expires)
            {
                var left = DateTimeOffset.FromUnixTimeMilliseconds(expires) - DateTimeOffset.UtcNow;
                Kit.Muted(view.Lapsed || left <= TimeSpan.Zero ? "It has lapsed. Renew it to show it again." : $"It lapses in {Math.Max(left.Days, 0)} days unless it's renewed.");
            }
        }

        DrawOffTheStage(site);
        if (view is null || bench.Shared() is not { MayPublish: true })
        {
            Kit.MutedWrapped("Only your group's owners and projectionists can move, resize or remove it.");
            return;
        }

        ImGui.Spacing();
        DrawReshape(site, view);
        DrawTurnAndMove(site, view);
        if (Kit.Button(view.IsPublic ? "Show to my group only" : "Show to everyone", view.IsPublic ? "Only your group sees it." : "Everyone with the plugin is asked whether to join it. It's looked at before it's listed.", WhyBusy()))
        {
            anchors.Lantern.ShowTo(view, view.IsPublic ? AnchorView.Troupe : AnchorView.Public);
        }

        if (view.ExpiresAtMs is not null)
        {
            ImGui.SameLine();
            if (Kit.Button("Renew", "Keep it standing longer.", WhyBusy()))
            {
                anchors.Lantern.Renew(view);
            }
        }

        ImGui.SameLine();
        if (Confirm.Button("Remove the anchor", $"This takes {view.Name} out of the world for everyone, with its stage. Your copy of the scene stays on this computer.", "Remove it", whyNot: WhyBusy()))
        {
            anchors.Lantern.Remove(view);
        }

        DrawWhatLanternSaid();
    }

    private void DrawReshape(SiteAnchor site, AnchorView view)
    {
        var (chosenShape, chosenSize) = reshaping ?? (site.Footprint.Shape, site.Footprint.Size);
        using (var grid = new PropertyGrid("reshape"))
        {
            if (grid.Shown)
            {
                DrawShapeAndSize(ref chosenShape, ref chosenSize, "reshape");
            }
        }

        reshaping = chosenShape == site.Footprint.Shape && chosenSize == site.Footprint.Size ? null : (chosenShape, chosenSize);
        if (Reshaped is not { } reshaped)
        {
            return;
        }

        var whyNot = reshaped.WhyOverBudget(bench.Scene)
            ?? Strays(reshaped)
            ?? WhyNotHere(reshaped.Footprint, site.Position, site.Id, checksTheGround: false)
            ?? (reshaped.Footprint.Size > site.Footprint.Size ? WhyNoSlot(view.TroupeId, reshaped.Footprint.Size, view.IsPublic) : null);
        if (Kit.Button("Resize", "Resize to the outline shown.", whyNot ?? WhyBusy()))
        {
            anchors.Lantern.Reshape(view, chosenShape, chosenSize);
            reshaping = null;
        }

        ImGui.SameLine();
        if (Kit.Button("Cancel"))
        {
            reshaping = null;
        }
    }

    private void DrawTurnAndMove(SiteAnchor site, AnchorView view)
    {
        if (site.Footprint.Turns)
        {
            foreach (var (steps, icon, tip) in new[] { (-1, FontAwesomeIcon.Undo, "Turn 15° left"), (1, FontAwesomeIcon.Redo, "Turn 15° right") })
            {
                var turned = site with { Footprint = site.Footprint.TurnedBy(steps) };
                if (Kit.IconButton(icon, tip, Strays(turned) ?? WhyNotHere(turned.Footprint, site.Position, site.Id, checksTheGround: false) ?? WhyBusy()))
                {
                    anchors.Lantern.Turn(view, turned.Footprint.Rotation);
                }

                ImGui.SameLine();
            }
        }

        var moved = bench.PlayerPosition is { } feet ? site with { Position = feet } : null;
        var whyNotMoved = moved is null ? "Log in to a character first." : Strays(moved) ?? WhyNotHere(moved.Footprint, moved.Position, site.Id);
        if (Kit.IconTextButton(FontAwesomeIcon.StreetView, "Move it here", "Move the anchor to where you stand. Its scene stays put.", whyNotMoved ?? WhyBusy()) && Ground(bench.PlayerPosition) is { } ground)
        {
            anchors.Lantern.Move(view, ground);
        }
    }

    // What the anchor leaves out of its stage, being outside its outline or in a place it keeps clear.
    private void DrawOffTheStage(SiteAnchor site)
    {
        var off = site.OffTheStage(bench.Scene).Union(anchors.KeptClearHere.Inside(bench.Scene)).ToList();
        if (off.Count == 0)
        {
            return;
        }

        var them = off.Count == 1 ? "it" : "them";
        Kit.Notice(FontAwesomeIcon.ExclamationTriangle, $"{Counted.Of(off.Count, "thing")} outside the outline or too near an aetheryte, shard or NPC: hidden and not published.", Palette.Caution);
        if (Kit.Button($"Select {them}"))
        {
            bench.Selection.Select(off);
        }

        ImGui.SameLine();
        if (Kit.Button($"Remove {them}"))
        {
            bench.Apply(scene => off.Aggregate(scene, (kept, id) => kept.Without(id)));
        }
    }

    private static void DrawShapeAndSize(ref AnchorShape shape, ref AnchorSize size, string id)
    {
        PropertyGrid.Row("Shape");
        foreach (var each in Enum.GetValues<AnchorShape>())
        {
            if (ImGui.RadioButton($"{each}##{id}-shape", shape == each))
            {
                shape = each;
            }

            ImGui.SameLine();
        }

        ImGui.NewLine();
        PropertyGrid.Row("Size", "Larger holds more and takes a larger slot.");
        foreach (var each in Enum.GetValues<AnchorSize>())
        {
            if (ImGui.RadioButton($"{each}##{id}-size", size == each))
            {
                size = each;
            }

            ImGui.SameLine();
        }

        ImGui.NewLine();
    }

    private static void DrawTurn(ref int rotation)
    {
        if (Kit.IconButton(FontAwesomeIcon.Undo, "Turn 15° left"))
        {
            rotation = (rotation - AnchorFootprint.TurnStep + AnchorFootprint.FullTurn) % AnchorFootprint.FullTurn;
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Redo, "Turn 15° right"))
        {
            rotation = (rotation + AnchorFootprint.TurnStep) % AnchorFootprint.FullTurn;
        }

        ImGui.SameLine();
        ImGui.TextUnformatted($"{rotation}°");
    }

    private void DrawWhatLanternSaid()
    {
        if (anchors.Lantern.IsBusy)
        {
            Kit.Muted("Asking Lantern…");
        }
        else if (anchors.Lantern.Notice is { } notice)
        {
            Kit.Muted(notice);
        }
    }

    private List<TroupeMembership> GroupsThatMaySetDown() => [.. lantern.Me?.Troupes.Where(troupe => troupe.MayRegisterVenues) ?? []];

    private string? WhyNotAtAll()
    {
        if (lantern.State != LinkState.Linked || lantern.CharacterIsAdded != true)
        {
            return "Link this device and add this character first (Settings, Lantern).";
        }

        if (!GroundTakesAnchors)
        {
            return "Projection Anchors stand only in towns, the open fields and housing streets.";
        }

        return GroupsThatMaySetDown().Count == 0 ? "Only a group's owners and projectionists can set down its anchors." : null;
    }

    // Towns and the open fields, read from what the game says the territory is for, and a housing ward's streets.
    private bool GroundTakesAnchors =>
        liveState.Location.Kind == StageKind.Ward || anchors.IntendedUse is not { } use || OpenWorldGround.Allows(use);

    private string? WhyBusy() => anchors.Lantern.IsBusy ? "Waiting for Lantern." : null;

    // Whether a footprint may stand here: on ground that allows it, clear of the places it keeps clear of, and off every
    // other anchor known here. A public one also keeps its distance.
    private string? WhyNotHere(AnchorFootprint footprint, Vector3? at, Guid? itself, bool checksTheGround = true)
    {
        if (at is not { } anchor)
        {
            return "Log in to a character first.";
        }

        if (checksTheGround && !GroundTakesAnchors)
        {
            return "Only in towns, open fields and housing streets.";
        }

        var location = liveState.Location;
        if (location.Kind == StageKind.Ward && PlotLand.CoveredBy(location.TerritoryType, footprint, anchor) is { } plot)
        {
            return $"Reaches plot {plot.Plot + 1}. Move further onto the street.";
        }
        if (anchors.KeptClearIn(location.TerritoryType) is not { } zones)
        {
            return "Reading which places must stay clear…";
        }

        if (zones.CoveredBy(footprint, anchor) is { } covered)
        {
            return $"Covers {covered.What}. Move further away.";
        }

        var others = anchors.Lantern.Sites.Where(sighting => sighting.Anchor.Id != itself && sighting.Anchor.Site is { } other && other.StandsIn(location, anchors.Instance));
        foreach (var other in others)
        {
            var site = other.Anchor.Site!;
            if (AnchorFootprint.Overlap(footprint, anchor, site.Footprint, site.Position))
            {
                return $"Overlaps {other.Anchor.Name}.";
            }

            if (showsToEveryone && other.Anchor.IsPublic && AnchorSpacing.Between(anchor, site.Position) < AnchorSpacing.Least)
            {
                return $"Public anchors stand {AnchorSpacing.Least:0} yalms apart. {other.Anchor.Name} is {AnchorSpacing.Between(anchor, site.Position):0}.";
            }
        }

        return null;
    }

    private string? WhyNoSlot(Guid troupe, AnchorSize wanted, bool isPublic)
    {
        if (!anchors.Lantern.Groups.TryGetValue(troupe, out var group))
        {
            return "Asking Lantern for free slots…";
        }

        var slots = group.Slots;
        var fits = isPublic ? slots.PublicGroup.CanTake(wanted) && slots.PublicYours.CanTake(wanted) : slots.GroupOnly.CanTake(wanted);
        return fits ? null : $"There's no {AnchorView.NameOf(wanted)} {(isPublic ? "public" : "group")} anchor left to set down. Remove one, or choose a smaller size.";
    }

    private string? Strays(SiteAnchor moved)
    {
        var count = moved.OffTheStage(bench.Scene).Count();
        return count == 0 ? null : $"{Counted.Of(count, "thing")} would end up outside the outline. Move {(count == 1 ? "it" : "them")} first.";
    }

    private void AskForTheGroup(Guid troupe)
    {
        if (groupsAsked.Add(troupe))
        {
            anchors.Lantern.ListGroup(troupe);
        }
    }

    private AnchorGround? Ground(Vector3? at)
    {
        var location = liveState.Location;
        return at is { } anchor && anchors.IntendedUse is { } use
            ? new AnchorGround((int)location.WorldId, (int)location.TerritoryType, (int)use, anchors.Instance, [anchor.X, anchor.Y, anchor.Z])
            : null;
    }

    private static string Describe(AnchorFootprint footprint) => footprint.Shape switch
    {
        AnchorShape.Circle => $"{Capital(AnchorView.NameOf(footprint.Size))} circle, {footprint.Half.X * 2f:0} yalms",
        _ => $"{Capital(AnchorView.NameOf(footprint.Size))} {AnchorView.NameOf(footprint.Shape)}, {footprint.Half.X * 2f:0.#} × {footprint.Half.Y * 2f:0.#} yalms",
    };

    private static string Holds(AnchorSize size)
    {
        var budget = AnchorBudget.For(size);
        return $"Holds {budget.Furnishings} furnishings, {budget.Lights} lights, {budget.Effects} effects and {budget.Zones} zones.";
    }

    private static string ReviewOf(AnchorView view) => view.Review switch
    {
        "pending" => ", once it's been looked at",
        "held" => $", but it's held back{(view.ReviewNote is { Length: > 0 } note ? $": {note}" : string.Empty)}",
        "removed" => ", but it was taken down",
        _ => string.Empty,
    };
}
