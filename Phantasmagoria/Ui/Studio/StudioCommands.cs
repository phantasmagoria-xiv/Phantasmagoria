using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;

namespace Phantasmagoria.Ui.Studio;

// Also holds words the action should be found by that its title does not say.
internal sealed record StudioAction(string Title, string Kind, Action Run, string? Shortcut = null, string? WhyNot = null, string? Also = null)
{
    public string Searched => Also is null ? Title : $"{Title} {Also}";
}

// Everything the command box can do, gathered afresh each time it opens.
internal sealed class StudioCommands(
    Workbench bench,
    SharingControls sharing,
    RealWorldSwitch realWorld,
    ShowMaster master,
    CueDeck deck,
    LookShelf looks,
    SnapshotShelf snapshots,
    IReadOnlyList<IStudioPanel> panels,
    Action openSettings,
    Action openPlaybill,
    Action openSetup,
    Action openTutorials)
{
    public IReadOnlyList<StudioAction> All()
    {
        List<StudioAction> all = [.. Windows(), .. Stages()];
        if (bench.Stage is null || bench.IsClosed)
        {
            all.AddRange(Panels().Where(action => action.Title == $"Show the {Workspaces.Stages} panel"));
            return all;
        }

        all.AddRange(Edits());
        all.AddRange(EffectLooks());
        all.AddRange(Show());
        all.AddRange(Looks());
        all.AddRange(Snapshots());
        all.AddRange(Panels());
        all.AddRange(OnStage());
        all.AddRange(Placeables());
        return all;
    }

    // From a yard's street: let go of the yard, or take it up again.
    private IEnumerable<StudioAction> Stages()
    {
        if (bench.HoldsTheYardFromTheStreet)
        {
            yield return new StudioAction("Let go of the yard", "stage", bench.LetGoOfTheYard);
        }
        else if (bench.YardLetGo is not null)
        {
            yield return new StudioAction("Work on the yard again", "stage", bench.TakeUpTheYard);
        }
    }

    private IEnumerable<StudioAction> Windows()
    {
        foreach (var arrangement in Workspaces.All)
        {
            yield return new StudioAction($"Workspace: {arrangement.Name}", "workspace", () => bench.Show(arrangement.Workspace), Shortcuts.LabelOf(Shortcuts.For(arrangement.Workspace)));
        }

        yield return new StudioAction(
            bench.Layouts.Layout.ShellInView == Shell.World ? "Layout: classic window" : "Layout: World-first (preview)",
            "layout",
            bench.SwapLayout,
            Shortcuts.LabelOf(StudioCommand.SwapLayout),
            Also: "minified compact overlay window");
        if (bench.Layouts.Layout.ShellInView == Shell.World)
        {
            yield return new StudioAction(
                bench.IsFocused ? "Focus: show the controls" : "Focus: hide the controls",
                "layout",
                bench.FocusOrNot,
                Shortcuts.LabelOf(StudioCommand.Focus),
                Also: "hide shell clear screen zen");
        }

        if (bench.Layouts.Layout.InTheWorld.HasMovedPieces)
        {
            yield return new StudioAction(
                "Layout: put everything back",
                "layout",
                () => bench.Layouts.Change(layout => layout.WithWorld(layout.InTheWorld.WithEverythingBack())),
                Also: "pieces positions reset home dock capsule");
        }

        yield return new StudioAction("Open Settings", "window", openSettings);
        yield return new StudioAction("Open the Playbill", "window", openPlaybill);
        yield return new StudioAction("Open Setup", "window", openSetup);
        yield return new StudioAction("Open the tutorials", "window", openTutorials, Also: "help show me around guide tour learn how");
        yield return realWorld.ScenesAreHeldBack
            ? new StudioAction("Allow scenes again", "safety", realWorld.AllowScenesAgain)
            : new StudioAction("Hide everything", "safety", realWorld.Restore);
    }

    private IEnumerable<StudioAction> Edits()
    {
        var selected = bench.Selection.All.Count;
        var nothing = selected == 0 ? "Nothing is selected." : null;
        var fewerThanTwo = bench.Selection.Movable.Count < 2 ? "Select two or more unlocked items." : null;
        var fewerThanThree = bench.Selection.Movable.Count < 3 ? "Select three or more unlocked items." : null;

        yield return new StudioAction("Undo", "edit", bench.Undo, Shortcuts.LabelOf(StudioCommand.Undo), bench.Editor.CanUndo ? null : "Nothing to undo.");
        yield return new StudioAction("Redo", "edit", bench.Redo, Shortcuts.LabelOf(StudioCommand.Redo), bench.Editor.CanRedo ? null : "Nothing to redo.");
        yield return bench.Placement.IsArmed
            ? new StudioAction($"Stop placing {bench.Placement.Label}", "place", bench.StopPlacing, "Esc")
            : new StudioAction(
                bench.Brush is { } brush ? $"Place {brush.Label} again" : "Place again",
                "place",
                bench.PlaceAgain,
                Shortcuts.LabelOf(StudioCommand.PlaceAgain),
                bench.Brush is null ? "Nothing placed yet." : null);
        yield return new StudioAction("Add a zone at my feet", "zone", bench.AddZoneAtMyFeet, WhyNot: bench.WhyNoZone);
        yield return new StudioAction("Place a zone in the world", "zone", bench.PlaceAZone, WhyNot: bench.WhyNoZone);
        yield return new StudioAction(
            sharing.EditsLive ? "Turn live editing off" : "Turn live editing on",
            "sharing",
            () => sharing.EditLive(!sharing.EditsLive),
            WhyNot: sharing.WhyNotShared);
        yield return new StudioAction("Publish", "sharing", sharing.Publish, WhyNot: sharing.WhyNotPublish);
        yield return new StudioAction("Select everything", "edit", bench.SelectEverything, Shortcuts.LabelOf(StudioCommand.SelectEverything));
        yield return new StudioAction("Duplicate the selection", "edit", bench.DuplicateSelection, Shortcuts.LabelOf(StudioCommand.DuplicateSelection), nothing);
        yield return new StudioAction("Delete the selection", "edit", bench.DeleteSelection, Shortcuts.LabelOf(StudioCommand.DeleteSelection), nothing);
        yield return new StudioAction("Hide or show the selection", "edit", bench.HideOrShowSelection, Shortcuts.LabelOf(StudioCommand.HideOrShowSelection), nothing);
        yield return new StudioAction("Align the selection on X", "arrange", () => bench.AlignSelection(AlignAxis.X), WhyNot: fewerThanTwo);
        yield return new StudioAction("Align the selection on Z", "arrange", () => bench.AlignSelection(AlignAxis.Z), WhyNot: fewerThanTwo);
        yield return new StudioAction("Distribute the selection evenly", "arrange", bench.DistributeSelection, WhyNot: fewerThanThree);
        yield return new StudioAction("Drop the selection to the floor", "arrange", bench.DropSelection, WhyNot: nothing);
        yield return new StudioAction("Frame the selection", "camera", bench.FrameSelection, Shortcuts.LabelOf(StudioCommand.FrameSelection), bench.WhyNoFraming);
        yield return new StudioAction(
            bench.Layouts.Layout.Snapping.IsOn ? "Turn snapping off" : "Turn snapping on",
            "arrange",
            () => bench.Layouts.Change(layout => layout with { Snapping = layout.Snapping with { IsOn = !layout.Snapping.IsOn } }));
    }

    private IEnumerable<StudioAction> EffectLooks()
    {
        var chosen = bench.Scene.EffectsOf(bench.Selection.All.ToHashSet());
        var none = chosen is null ? "Select an effect first." : null;
        foreach (var preset in EffectLookPreset.All)
        {
            yield return new StudioAction($"Tint selected effects: {preset.Name}", "effect look", () => bench.Apply(scene => scene.Relooked(SelectedEffects(), preset.On)), WhyNot: none);
        }

        yield return new StudioAction(
            "Reset effect look",
            "effect look",
            () => bench.Apply(scene => scene.Relooked(SelectedEffects(), _ => EffectLook.Plain)),
            WhyNot: none ?? (chosen!.AnyHasALook ? null : "Already plain."));
    }

    private HashSet<Guid> SelectedEffects() => bench.Scene.Effects.Where(effect => bench.Selection.All.Contains(effect.Id)).Select(effect => effect.Id).ToHashSet();

    private IEnumerable<StudioAction> Show()
    {
        yield return new StudioAction("Stop all cues", "cue", master.StopAll, WhyNot: master.WhyNotRelease);
        yield return new StudioAction("Reset to base", "cue", master.ResetToBase, WhyNot: master.WhyNotRelease);
        yield return new StudioAction(master.IsDark ? "Lights on" : "Blackout", "cue", master.BlackoutOrLightsUp, WhyNot: master.WhyNoBlackout);

        var playing = deck.Playing.Select(play => play.CueId).ToHashSet();
        foreach (var cue in deck.Cues)
        {
            yield return new StudioAction($"Fire cue: {cue.Label}", "cue", () => deck.Fire(cue.Id), WhyNot: deck.WhyNotFire);
            if (playing.Contains(cue.Id))
            {
                yield return new StudioAction($"Stop cue: {cue.Label}", "cue", () => deck.Stop(cue.Id, master.FadeMs), WhyNot: deck.WhyNotFire);
            }
        }
    }

    private IEnumerable<StudioAction> Looks()
    {
        var whyNot = looks.WhyNot;
        foreach (var look in looks.Saved)
        {
            yield return new StudioAction($"Use look: {look.Name}", "look", () => looks.Wear(look), WhyNot: whyNot);
        }

        foreach (var starter in StarterLooks.All)
        {
            yield return new StudioAction($"Use look: {starter.Name}", "starter look", () => looks.Wear(starter), WhyNot: whyNot);
        }
    }

    private IEnumerable<StudioAction> Snapshots() =>
        snapshots.Library.Snapshots.Select(snapshot =>
            new StudioAction($"Open saved stage: {snapshot.Name}", "saved stage", () => snapshots.Open(snapshot), WhyNot: snapshots.WhyNot));

    private IEnumerable<StudioAction> Panels() =>
        panels.Select(panel => new StudioAction($"Show the {panel.Title} panel", "panel", () => bench.ShowPanel(panel.Title)));

    private IEnumerable<StudioAction> OnStage()
    {
        var scene = bench.Scene;
        foreach (var folder in bench.Kept.FoldersWith(scene).Order(StringComparer.OrdinalIgnoreCase))
        {
            yield return new StudioAction($"Select folder: {folder}", "folder", () => bench.Selection.Select(scene.Within(folder)));
        }

        foreach (var item in bench.Outline)
        {
            yield return new StudioAction($"Select {item.Title}", KindOf(item.Kind), () => bench.Selection.Selected = item.Id);
        }
    }

    private IEnumerable<StudioAction> Placeables() =>
        panels.OfType<IPlaceableSource>()
            .OrderBy(source => source.Noun == "furnishing" || source.Noun == "effect")
            .SelectMany(source => source.Placeables.Select(placeable => new StudioAction($"Place {placeable.Name}", placeable.Kind ?? source.Noun, placeable.Arm)));

    private static string KindOf(OutlineKind kind) => kind switch
    {
        OutlineKind.Light => "light in scene",
        OutlineKind.Effect => "effect in scene",
        OutlineKind.Zone => "zone in scene",
        _ => "furnishing in scene",
    };
}
