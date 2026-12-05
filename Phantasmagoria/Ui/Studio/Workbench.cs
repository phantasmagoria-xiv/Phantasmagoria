using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// Something a browser offers to put down: placeAt is given the spot on the ground and a heading in degrees.
// WhyNoRoom answers why the scene is already too full to take one more of it. Settings draws, in the inspector, what the
// owning panel lets the host set before placing.
internal sealed record Brush(object Owner, string Label, Action<Vector3, float> PlaceAt, Func<Scene, string?>? WhyNoRoom = null)
{
    public Action? Settings { get; init; }

    public string SettingsTitle { get; init; } = "Light";

    public bool CanBeSolid { get; init; } = true;

    public Drafted Drafts { get; init; } = Drafted.Everything;
}

// Which of the inspector's settings for the next item a brush takes.
internal enum Drafted
{
    Nothing,
    Lift,
    NameAndLift,
    Everything,
}

// What every panel of the studio works on: the scene being edited, what is selected, and the edits common to them all.
internal sealed class Workbench(
    SceneRealiser realiser,
    SceneSelection selection,
    PlacementTool placement,
    IObjectTable objects,
    CapabilityRegistry capabilities,
    FurnishingCatalogue furnishings,
    StudioLayoutStore layouts)
{
    public const string OverTheLimit = "Not added: over the scene's limit.";
    private const long NoticeLifetimeMs = 8000;
    private const float ZoneMiddleAboveTheGround = 1f;
    private static readonly object ZoneBrush = new();

    private readonly HashSet<Guid> soloed = [];
    private readonly HashSet<Guid> zonesShown = [];
    private readonly HashSet<Guid> zonesSeen = [];
    private IReadOnlyDictionary<Guid, Guid> zoned = new Dictionary<Guid, Guid>();
    private Scene? outlinedScene;
    private bool outlinedForAGuest;
    private int outlinedEffectNames;
    private object? outlinedFurnishingNames;
    private IReadOnlyList<OutlineItem> outline = [];
    private IReadOnlySet<Guid> onStage = new HashSet<Guid>();
    private StageOutline keptWithoutAStage = StageOutline.Nothing;
    private (string? Stage, StageOutline? Kept) sightFor;
    private (Scene? Scene, int Changes) factsFor;
    private SelectionFacts facts = SelectionFacts.Nothing;
    private string? notice;
    private bool noticeIsBad;
    private long noticeGivenAt;
    private (int Count, int Frame) lockedSkipped;

    // The height of the game's ground under a point, when it has any there.
    public Func<Vector3, float?> GroundUnder { get; init; } = _ => null;

    public Func<Vector3, Vector3, float, bool> FrameCamera { get; init; } = (_, _, _) => false;

    // What the game's effect files are called on screen.
    public EffectCatalogue? Effects { get; init; }

    // The venue whose stage the player stands on, when there is one, whether or not they have joined it.
    public Func<SharedStage?> Shared { get; init; } = () => null;

    // A venue's stage the player cannot edit: nothing of it is shown or worked on here. Every panel and tool asks this.
    public SharedStage? ClosedStage => Shared() is { } shared && StudioAccess.IsClosedTo(shared) ? shared : null;

    public bool IsClosed => ClosedStage is not null;

    // The names and notes hosts write on items are for hosts.
    public bool ShowsWhatHostsWrote => !IsClosed;

    public Workspace Workspace => layouts.Layout.Workspace;

    public void Show(Workspace workspace) => layouts.Change(layout => layout with { Workspace = workspace });

    // Asks for the other layout. The Studio changes over in the first frame nothing is in the hand.
    public void SwapLayout() => layouts.Change(layout => layout.Swapped());

    private bool isFocused;

    // Focus hides the whole of World-first and leaves the scene, the cue keys and the command box working. It is of
    // World-first only, and lasts until it is left or the plugin is reloaded.
    public bool IsFocused => isFocused && layouts.Layout.ShellInView == Shell.World;

    public void FocusOrNot()
    {
        isFocused = !IsFocused && layouts.Layout.ShellInView == Shell.World;
        if (isFocused)
        {
            placement.Disarm();
        }
    }

    public void LeaveFocus() => isFocused = false;

    // Set by whoever wants the command box opened. The title bar opens it and clears this.
    public bool CommandBoxIsWanted { get; set; }

    // Set by the layout in force: brings a panel's tab or window to the front, changing workspace if it must.
    public Action<string> ShowPanel { get; set; } = _ => { };

    public SceneSelection Selection => selection;

    private int? selectionWhenTheWholeSceneWasAskedFor;

    // Lasts until the selection next changes.
    public bool IsLookingAtTheWholeScene => selectionWhenTheWholeSceneWasAskedFor == selection.Changes;

    public void LookAtTheWholeScene() => selectionWhenTheWholeSceneWasAskedFor = selection.Changes;

    public void LookAtTheSelection() => selectionWhenTheWholeSceneWasAskedFor = null;

    public PlacementTool Placement => placement;

    public StudioLayoutStore Layouts => layouts;

    public SceneEditor Editor => realiser.Editor;

    public Scene Scene => realiser.Editor.Current;

    public ActiveStage? Stage => realiser.Stage;

    public PlotLand? Land => realiser.Land;

    // The Projection Anchor of the open-world stage the player stands on.
    public SiteAnchor? Site => realiser.Site;

    public const string StreetNotice =
        "On the street. Go onto a plot, into a house or onto an anchor to build.";

    public bool IsInTheOpenWorld => realiser.IsInTheOpenWorld;

    public bool IsOnTheStreet => realiser.IsOnTheStreet;

    public bool HoldsTheYardFromTheStreet => realiser.HoldsTheYardFromTheStreet;

    public ActiveStage? YardLetGo => realiser.YardLetGo;

    public void LetGoOfTheYard()
    {
        realiser.LetGoOfTheYard();
        Say("Let go of the yard.");
    }

    public void TakeUpTheYard() => realiser.TakeUpTheYard();

    // What this stage may hold: an open-world stage as much as its size allows, any other as much as a scene may.
    public AnchorBudget StageBudget => Room.Budget;

    // The same, in the words the Studio uses when the stage is full.
    public StageRoom Room => StageRoom.Of(Site);

    // How many items the stage leaves out of what is shown and shared, being off its land or outline.
    public int LeftOffTheStage => realiser.LeftOffTheStage(Scene);

    public int SceneryLoading => realiser.SceneryLoading;

    public bool HasUnsavedChanges => realiser.HasUnsavedChanges;

    public SubStages SubStages => realiser.SubStages;

    public Vector3? PlayerPosition => objects.LocalPlayer?.Position;

    // What was last armed for placing, which the tool row's Place puts on the pointer again.
    public Brush? Brush { get; private set; }

    // What the inspector set for the next item. A new kind of item starts plain.
    public PlacingDraft Draft { get; set; } = PlacingDraft.Plain;

    private PlacingDraft? placingWith;
    private Scene? rehearsed;
    private bool rehearsing;

    // A panel holding something of its own that Delete should remove offers this each frame. The key then leaves the selection alone.
    public Action? DeleteInstead { get; set; }

    public (string Text, bool IsBad)? Notice =>
        notice is not null && System.Environment.TickCount64 - noticeGivenAt < NoticeLifetimeMs ? (notice, noticeIsBad) : null;

    // Words said about an edit that skipped locked items, in the frame it was made, end with how many were skipped.
    public void Say(string text, bool isBad = false)
    {
        if (rehearsing)
        {
            return;
        }

        var skipped = !isBad && lockedSkipped.Frame == ImGui.GetFrameCount() ? lockedSkipped.Count : 0;
        lockedSkipped = default;
        (notice, noticeIsBad, noticeGivenAt) = (LockedItems.With(text, skipped), isBad, System.Environment.TickCount64);
    }

    public IReadOnlyList<OutlineItem> Outline
    {
        get
        {
            FollowTheScene();
            return outline;
        }
    }

    public SelectionFacts Facts
    {
        get
        {
            FollowTheScene();
            if (!ReferenceEquals(factsFor.Scene, Scene) || factsFor.Changes != selection.Changes)
            {
                factsFor = (Scene, selection.Changes);
                facts = SelectionFacts.Of(Scene, selection.All);
            }

            return facts;
        }
    }

    public string LabelOf(Guid id) => Outline.FirstOrDefault(item => item.Id == id)?.Title ?? "item";

    // What this host keeps to themselves about the stage's outline. It is saved with the layout, stage by stage, and never sent.
    public StageOutline Kept => Stage is { } stage ? layouts.Layout.OutlineOf(stage.Key) : keptWithoutAStage;

    // While anything is soloed, only that is shown here. Forgotten when the plugin closes.
    public IReadOnlySet<Guid> Soloed => soloed;

    public void Keep(Func<StageOutline, StageOutline> change)
    {
        if (Stage is { } stage)
        {
            layouts.Change(layout => layout.WithOutline(stage.Key, change(layout.OutlineOf(stage.Key))));
        }
        else
        {
            keptWithoutAStage = change(keptWithoutAStage);
        }

        FollowWhatIsKept();
    }

    // An edit made in the outliner: a folder it empties stays as an empty folder instead of vanishing with its last item.
    public bool ApplyKeepingFolders(Func<Scene, Scene> change, string? gesture = null)
    {
        var before = Scene;
        var applied = Apply(change, gesture);
        if (applied && !rehearsing)
        {
            var after = Scene;
            Keep(kept => kept.Following(before, after));
        }

        return applied;
    }

    public string? WhyNoEditing(CapabilityId? needed = null)
    {
        if (realiser.Stage is null)
        {
            return realiser.IsOnTheStreet ? StreetNotice
                : realiser.IsInTheOpenWorld ? "Not on a Projection Anchor. Stand on one of yours, or set one down."
                : "Not in a house. Build inside a house or its yard.";
        }

        if (objects.LocalPlayer is null)
        {
            return "Log in to a character first.";
        }

        if (ClosedStage is { } closed)
        {
            return StudioAccess.ClosedNotice(closed);
        }

        if (needed is { } capability && !capabilities.IsUsable(capability))
        {
            var status = capabilities.StatusOf(capability);
            return $"Not working in this game version ({PlainWords.Of(status.State)}{(status.Detail is null ? string.Empty : $": {status.Detail}")}).";
        }

        return null;
    }

    public bool Apply(Func<Scene, Scene> change, string? gesture = null)
    {
        if (ClosedStage is { } closed)
        {
            Say(StudioAccess.ClosedNotice(closed), isBad: true);
            return false;
        }

        var drafting = placingWith;
        if (rehearsing)
        {
            rehearsed = drafting is null ? change(Scene) : drafting.Onto(Scene, change(Scene));
            return true;
        }

        var applied = Editor.Apply(drafting is null ? change : scene => drafting.Onto(scene, change(scene)), gesture);
        if (!applied)
        {
            Say(OverTheLimit, isBad: true);
        }
        else if (Editor.LockedLeftAlone is > 0 and var skipped)
        {
            Say(LockedItems.Skipped(skipped));
            lockedSkipped = (skipped, ImGui.GetFrameCount());
        }

        return applied;
    }

    public void Undo()
    {
        if (!IsClosed)
        {
            Editor.Undo();
        }
    }

    public void Redo()
    {
        if (!IsClosed)
        {
            Editor.Redo();
        }
    }

    public void DeleteSelection()
    {
        if (selection.All.Count == 0)
        {
            return;
        }

        var ids = selection.All.ToHashSet();
        var before = Scene.ItemCount();
        if (Apply(scene => scene.Without(ids).Rehomed()) && before - Scene.ItemCount() is > 0 and var deleted)
        {
            Say(deleted == 1 ? "Deleted 1 item." : $"Deleted {deleted} items.");
        }
    }

    public void DuplicateSelection()
    {
        if (selection.All.Count == 0 || IsClosed)
        {
            return;
        }

        var duplication = Scene.Duplicated(selection.All.ToHashSet(), Guid.NewGuid);
        if (Apply(_ => duplication.After))
        {
            selection.Select(duplication.Copies);
        }
    }

    public void HideOrShowSelection() => HideOrShow(selection.All);

    public void HideOrShow(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count > 0)
        {
            Keep(kept => StillOnStage(kept).Hiding(ids, !ids.All(kept.Hidden.Contains)));
        }
    }

    public void LockOrUnlock(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count > 0)
        {
            Keep(kept => StillOnStage(kept).Locking(ids, !ids.All(kept.Locked.Contains)));
        }
    }

    // Soloing what is already the whole solo ends it. Adding puts more into the solo, or takes it out again.
    public void SoloOrNot(IReadOnlyCollection<Guid> ids, bool adding = false)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var all = ids.All(soloed.Contains);
        if (adding)
        {
            if (all)
            {
                soloed.ExceptWith(ids);
            }
            else
            {
                soloed.UnionWith(ids);
            }
        }
        else
        {
            var alone = all && soloed.Count == ids.Count;
            soloed.Clear();
            if (!alone)
            {
                soloed.UnionWith(ids);
            }
        }

        sightFor = default;
        FollowWhatIsKept();
    }

    public void EndSolo() => SoloOrNot([.. soloed]);

    // The zone an item belongs to, or nothing for an item on the main stage.
    public Guid? ZoneOf(Guid id)
    {
        FollowTheScene();
        return zoned.TryGetValue(id, out var zone) ? zone : null;
    }

    // The zones whose content is shown here wherever the player stands: those asked for, and any zone in a solo.
    // Guests are never shown a zone's content this way, and it is forgotten when the plugin closes.
    public IReadOnlySet<Guid> ZonesSeenWhileEditing
    {
        get
        {
            zonesSeen.Clear();
            foreach (var zone in IsClosed ? [] : Scene.Zones)
            {
                if (zonesShown.Contains(zone.Id) || soloed.Contains(zone.Id))
                {
                    zonesSeen.Add(zone.Id);
                }
            }

            return zonesSeen;
        }
    }

    public bool IsShownWhileEditing(Guid zone) => zonesShown.Contains(zone);

    public void ShowWhileEditing(Guid zone, bool shown)
    {
        if (shown)
        {
            zonesShown.Add(zone);
        }
        else
        {
            zonesShown.Remove(zone);
        }
    }

    public bool IsTheSoloOf(Guid zone) => soloed.Contains(zone) && Scene.ContentOf(zone).All(soloed.Contains);

    // A zone soloed with its content shows only that, wherever the player stands.
    public void SoloZone(Guid zone) => SoloOrNot([zone, .. Scene.ContentOf(zone)]);

    public void PutInZone(IReadOnlySet<Guid> ids, Guid? zone)
    {
        var scene = Scene;
        var moving = scene.Only(ids).Ids().Where(id => scene.ZoneWith(id) is null && scene.ZoneHolding(id) != zone).ToHashSet();
        if (moving.Count == 0)
        {
            return;
        }

        if (Apply(edited => edited.InZone(moving, zone)))
        {
            var items = Counted.Of(moving.Count, "item");
            Say(zone is { } id ? $"{items} in {LabelOf(id)}." : $"{items} shown everywhere.");
        }
    }

    // Hiding or locking is also when what was kept about items long gone is dropped, so the file does not grow for ever.
    private StageOutline StillOnStage(StageOutline kept)
    {
        FollowTheScene();
        return onStage.Count == 0 ? kept : kept.Without(id => !onStage.Contains(id));
    }

    public void SelectEverything() => selection.Select(Scene.Ids());

    public void MoveSelectionToMyFeet()
    {
        var ids = selection.Movable.ToHashSet();
        var locked = selection.All.Count - ids.Count;
        if (PlayerPosition is { } feet && Scene.FootingOf(ids) is { } footing)
        {
            Apply(scene => scene.Moved(ids, feet - footing));
        }

        if (locked > 0)
        {
            Say(LockedItems.Skipped(locked));
        }
    }

    // Puts the brush on the pointer: the next click in the world places it.
    public void StartPlacing(Brush brush)
    {
        if (Brush is not { } before || !ReferenceEquals(before.Owner, brush.Owner) || before.Label != brush.Label)
        {
            Draft = PlacingDraft.Plain;
        }

        Brush = brush;
        if (IsClosed)
        {
            return;
        }

        if (brush.WhyNoRoom?.Invoke(Scene) is { } whyNot)
        {
            placement.Disarm();
            Say(whyNot, isBad: true);
            return;
        }

        placement.Arm(brush.Owner, brush.Label, (ground, heading) => Drafting(brush.Owner, () => brush.PlaceAt(ground, heading)), (ground, heading) => Rehearse(brush, ground, heading));
    }

    // What a click here would add, shown as a hologram until the click. The panel's own adding runs against a copy of the
    // scene, with the selection held and the status line quiet. The new items keep the same names from frame to frame,
    // so the game moves them rather than making them again.
    private void Rehearse(Brush brush, Vector3? ground, float heading)
    {
        if (ground is not { } at || IsClosed)
        {
            realiser.Preview = [];
            return;
        }

        var before = Scene;
        (rehearsed, rehearsing, selection.IsHeld) = (null, true, true);
        try
        {
            Drafting(brush.Owner, () => brush.PlaceAt(at, heading));
        }
        finally
        {
            (rehearsing, selection.IsHeld) = (false, false);
        }

        realiser.Preview = rehearsed is { } after ? PlacingPreview.Of(before, after) : [];
    }

    // Adds what a panel adds as the inspector drafted it, when the panel holds the brush the draft was made for.
    public void Drafting(object owner, Action add)
    {
        placingWith = Brush is { } brush && ReferenceEquals(brush.Owner, owner) ? Draft : null;
        try
        {
            add();
        }
        finally
        {
            placingWith = null;
        }
    }

    public string? WhyNoZone => WhyNoEditing(CapabilityId.EnvironmentOverride) ?? Room.WhyNoRoomForAZone(Scene);

    public void AddZoneAtMyFeet()
    {
        if (PlayerPosition is { } feet)
        {
            AddZoneOn(feet);
        }
    }

    public void PlaceAZone() => StartPlacing(new Brush(ZoneBrush, "a zone", (ground, _) => AddZoneOn(ground), scene => Room.WhyNoRoomForAZone(scene)) { Drafts = Drafted.Nothing });

    // A new zone is a sphere with nothing switched on, selected so the inspector shows what it can change.
    private void AddZoneOn(Vector3 ground)
    {
        if (WhyNoZone is { } whyNot)
        {
            Say(whyNot, isBad: true);
            return;
        }

        var zone = Zone.At(Guid.NewGuid(), ground + Vector3.UnitY * ZoneMiddleAboveTheGround);
        if (Apply(scene => scene.WithZone(zone)))
        {
            selection.Selected = zone.Id;
            Say("Zone added. Pick what it changes in the inspector.");
        }
    }

    public void PlaceAgain()
    {
        if (Brush is { } brush)
        {
            StartPlacing(brush);
        }
    }

    public void StopPlacing() => placement.Disarm();

    // The brush on the pointer right now, if the inspector has anything to set for it.
    public Brush? Drafting() => Brush is { } brush && placement.IsArmedBy(brush.Owner) && !IsClosed && (brush.Drafts != Drafted.Nothing || brush.Settings is not null) ? brush : null;

    public void ForgetBrushOf(object owner)
    {
        if (Brush is { } brush && ReferenceEquals(brush.Owner, owner))
        {
            Brush = null;
            if (placement.IsArmedBy(owner))
            {
                placement.Disarm();
            }
        }
    }

    public void AlignSelection(AlignAxis axis)
    {
        if (selection.First is { } anchor)
        {
            Arrange(items => Arranging.Aligned(items, anchor, axis), $"Aligned to {LabelOf(anchor)}.");
        }
    }

    public void DistributeSelection() => Arrange(Arranging.Distributed, "Spaced evenly.");

    public string? WhyNoFraming => selection.All.Count == 0 ? "Nothing is selected." : null;

    public void FrameSelection()
    {
        if (Scene.SphereAround(selection.All) is not { } sphere)
        {
            Say("Nothing is selected.", isBad: true);
        }
        else if (objects.LocalPlayer is not { } player || !FrameCamera(player.Position, sphere.Centre, sphere.Radius))
        {
            Say("Can't move the camera now.", isBad: true);
        }
    }

    // Each item comes down to the game's ground under it, as one step to undo. One with no ground under it stays where it is.
    public void DropSelection()
    {
        Drop? drop = null;
        Arrange(items => (drop = Arranging.Dropped(items, GroundUnder)).Moves, () => drop!.Said, () => drop!.Said);
    }

    private void Arrange(Func<IReadOnlyList<(Guid Id, Vector3 Position)>, IReadOnlyDictionary<Guid, Vector3>> arranged, string done) =>
        Arrange(arranged, () => done, () => "Nothing had to move.");

    // Locked items are left out of the arranging, and the status line says how many were.
    private void Arrange(Func<IReadOnlyList<(Guid Id, Vector3 Position)>, IReadOnlyDictionary<Guid, Vector3>> arranged, Func<string> done, Func<string> nothingMoved)
    {
        var scene = Scene;
        var items = selection.Movable
            .Select(id => (Id: id, Placement: scene.PlacementOf(id)))
            .Where(item => item.Placement is not null)
            .Select(item => (item.Id, item.Placement!.Value.Position))
            .ToArray();
        var locked = selection.All.Count - selection.Movable.Count;
        var moves = arranged(items);
        if (moves.Count == 0)
        {
            Say(LockedItems.With(nothingMoved(), locked));
            return;
        }

        var from = items.ToDictionary(item => item.Id, item => item.Position);
        if (Apply(before => moves.Aggregate(before, (moved, move) => moved.Moved(new HashSet<Guid> { move.Key }, move.Value - from[move.Key]))))
        {
            Say(LockedItems.With(done(), locked));
        }
    }

    // The selection lets go of what has left the scene even while no panel that lists it is on screen.
    public void FollowTheSceneEvenWithNoPanelDrawn() => FollowTheScene();

    private void FollowTheScene()
    {
        var (scene, forAGuest, effectNames, furnishingNames) = (Scene, IsClosed, Effects?.Revision ?? 0, furnishings.NamesKnown());
        if (ReferenceEquals(outlinedScene, scene) && outlinedForAGuest == forAGuest && outlinedEffectNames == effectNames && Equals(outlinedFurnishingNames, furnishingNames))
        {
            return;
        }

        (outlinedScene, outlinedForAGuest, outlinedEffectNames, outlinedFurnishingNames) = (scene, forAGuest, effectNames, furnishingNames);
        outline = Core.Studio.Outline.ItemsOf(scene, furnishings.NameOf, withWhatHostsWrote: !forAGuest, nameOfEffect: Effects is null ? null : Effects.NameOf);
        onStage = scene.Ids();
        zoned = scene.ZonedItems();
        zonesShown.IntersectWith(onStage);
        selection.Forget(id => !onStage.Contains(id));
        soloed.IntersectWith(onStage);
        sightFor = default;
        FollowWhatIsKept();
    }

    // What is kept names items whether or not they are on the stage just now, so an undo that brings one back brings it back hidden or locked as it was.
    private void FollowWhatIsKept()
    {
        var kept = Kept;
        if (sightFor.Stage == Stage?.Key && ReferenceEquals(sightFor.Kept, kept))
        {
            return;
        }

        sightFor = (Stage?.Key, kept);
        var outOfSight = kept.Hidden.Intersect(onStage);
        if (soloed.Count > 0)
        {
            outOfSight = outOfSight.Union(onStage.Where(id => !soloed.Contains(id)));
        }

        if (!selection.Hidden.SetEquals(outOfSight))
        {
            selection.Hidden.Clear();
            selection.Hidden.UnionWith(outOfSight);
        }

        if (!selection.Locked.SetEquals(kept.Locked))
        {
            selection.Lock(kept.Locked);
        }
    }
}
