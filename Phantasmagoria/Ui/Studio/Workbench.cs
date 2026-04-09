using System.Numerics;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui.Studio;

// Something a browser offers to put down: placeAt is given the spot on the ground and a heading in degrees.
internal sealed record Brush(object Owner, string Label, Action<Vector3, float> PlaceAt);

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
    public const string OverTheLimit = "Not added: that would be more than a stage holds.";
    private const long NoticeLifetimeMs = 8000;

    private readonly HashSet<Guid> soloed = [];
    private Scene? outlinedScene;
    private bool outlinedForAGuest;
    private IReadOnlyList<OutlineItem> outline = [];
    private IReadOnlySet<Guid> onStage = new HashSet<Guid>();
    private StageOutline keptWithoutAStage = StageOutline.Nothing;
    private (string? Stage, StageOutline? Kept) sightFor;
    private (Scene? Scene, int Changes) factsFor;
    private SelectionFacts facts = SelectionFacts.Nothing;
    private string? notice;
    private bool noticeIsBad;
    private long noticeGivenAt;

    // The venue's shared stage the player stands on, when there is one.
    public Func<SharedStage?> Shared { get; init; } = () => null;

    // A venue's stage the player cannot edit: nothing of it is shown or worked on here. Every panel and tool asks this.
    public SharedStage? ClosedStage => Shared() is { } shared && StudioAccess.IsClosedTo(shared) ? shared : null;

    public bool IsClosed => ClosedStage is not null;

    // The names and notes hosts write on items are for hosts.
    public bool ShowsWhatHostsWrote => !IsClosed;

    public Workspace Workspace => layouts.Layout.Workspace;

    public void Show(Workspace workspace) => layouts.Change(layout => layout with { Workspace = workspace });

    // Set by whoever wants the command box opened. The title bar opens it and clears this.
    public bool CommandBoxIsWanted { get; set; }

    // Set by the studio window: brings a panel's tab or window to the front, changing workspace if it must.
    public Action<string> ShowPanel { get; set; } = _ => { };

    public SceneSelection Selection => selection;

    public PlacementTool Placement => placement;

    public StudioLayoutStore Layouts => layouts;

    public SceneEditor Editor => realiser.Editor;

    public Scene Scene => realiser.Editor.Current;

    public ActiveStage? Stage => realiser.Stage;

    public bool HasUnsavedChanges => realiser.HasUnsavedChanges;

    public Vector3? PlayerPosition => objects.LocalPlayer?.Position;

    // What was last armed for placing, which the tool row's Place puts on the pointer again.
    public Brush? Brush { get; private set; }

    // A panel holding something of its own that Delete should remove offers this each frame. The key then leaves the selection alone.
    public Action? DeleteInstead { get; set; }

    public (string Text, bool IsBad)? Notice =>
        notice is not null && System.Environment.TickCount64 - noticeGivenAt < NoticeLifetimeMs ? (notice, noticeIsBad) : null;

    public void Say(string text, bool isBad = false) => (notice, noticeIsBad, noticeGivenAt) = (text, isBad, System.Environment.TickCount64);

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
        if (applied)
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
            return "There is no stage here. Scenes exist only inside a house or on its yard.";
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
            return $"Unavailable in this game version ({status.State}{(status.Detail is null ? string.Empty : $": {status.Detail}")}).";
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

        var applied = Editor.Apply(change, gesture);
        if (!applied)
        {
            Say(OverTheLimit, isBad: true);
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
        Apply(scene => scene.Without(ids));
        Say(ids.Count == 1 ? "Deleted 1 item. Undo brings it back." : $"Deleted {ids.Count} items. Undo brings them back.");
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
        if (PlayerPosition is { } feet && Scene.FootingOf(ids) is { } footing)
        {
            Apply(scene => scene.Moved(ids, feet - footing));
        }
    }

    // Puts the brush on the pointer: the next click in the world places it.
    public void StartPlacing(Brush brush)
    {
        Brush = brush;
        if (!IsClosed)
        {
            placement.Arm(brush.Owner, brush.Label, brush.PlaceAt);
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

    // There is no way to ask the game for the ground under a spot, so several items come down to the lowest of them,
    // and one alone to the height the player stands at.
    public void DropSelection()
    {
        var floor = selection.Movable.Count == 1 ? PlayerPosition?.Y : null;
        Arrange(items => Arranging.Dropped(items, floor), "Dropped to the floor.");
    }

    private void Arrange(Func<IReadOnlyList<(Guid Id, Vector3 Position)>, IReadOnlyDictionary<Guid, Vector3>> arranged, string done)
    {
        var scene = Scene;
        var items = selection.Movable
            .Select(id => (Id: id, Placement: scene.PlacementOf(id)))
            .Where(item => item.Placement is not null)
            .Select(item => (item.Id, item.Placement!.Value.Position))
            .ToArray();
        var moves = arranged(items);
        if (moves.Count == 0)
        {
            Say("Nothing had to move.");
            return;
        }

        var from = items.ToDictionary(item => item.Id, item => item.Position);
        if (Apply(before => moves.Aggregate(before, (moved, move) => moved.Moved(new HashSet<Guid> { move.Key }, move.Value - from[move.Key]))))
        {
            Say(done);
        }
    }

    private void FollowTheScene()
    {
        var (scene, forAGuest) = (Scene, IsClosed);
        if (ReferenceEquals(outlinedScene, scene) && outlinedForAGuest == forAGuest)
        {
            return;
        }

        (outlinedScene, outlinedForAGuest) = (scene, forAGuest);
        outline = Core.Studio.Outline.ItemsOf(scene, furnishings.NameOf, withWhatHostsWrote: !forAGuest);
        onStage = scene.Ids();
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
