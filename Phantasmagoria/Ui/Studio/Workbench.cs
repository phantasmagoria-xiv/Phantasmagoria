using System.Numerics;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui.Studio;

internal sealed record Brush(object Owner, string Label, Action<Vector3> PlaceAt);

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

    private Scene? outlinedScene;
    private IReadOnlyList<OutlineItem> outline = [];
    private (Scene? Scene, int Changes) factsFor;
    private SelectionFacts facts = SelectionFacts.Nothing;
    private string? notice;
    private bool noticeIsBad;
    private long noticeGivenAt;

    public SceneSelection Selection => selection;

    public PlacementTool Placement => placement;

    public StudioLayoutStore Layouts => layouts;

    public SceneEditor Editor => realiser.Editor;

    public Scene Scene => realiser.Editor.Current;

    public ActiveStage? Stage => realiser.Stage;

    public bool HasUnsavedChanges => realiser.HasUnsavedChanges;

    public Vector3? PlayerPosition => objects.LocalPlayer?.Position;

    // The asset last chosen in a browser, which the toolbar's place tool puts down.
    public Brush? Brush { get; set; }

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

    public string LabelOf(Guid id) => Outline.FirstOrDefault(item => item.Id == id)?.Label ?? "item";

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

        if (needed is { } capability && !capabilities.IsUsable(capability))
        {
            var status = capabilities.StatusOf(capability);
            return $"Unavailable in this game version ({status.State}{(status.Detail is null ? string.Empty : $": {status.Detail}")}).";
        }

        return null;
    }

    public bool Apply(Func<Scene, Scene> change, string? gesture = null)
    {
        var applied = Editor.Apply(change, gesture);
        if (!applied)
        {
            Say(OverTheLimit, isBad: true);
        }

        return applied;
    }

    public void Undo() => Editor.Undo();

    public void Redo() => Editor.Redo();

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
        if (selection.All.Count == 0)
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
        if (ids.Count == 0)
        {
            return;
        }

        if (ids.All(selection.Hidden.Contains))
        {
            selection.Hidden.ExceptWith(ids);
        }
        else
        {
            selection.Hidden.UnionWith(ids);
        }
    }

    public void SelectEverything() => selection.Select(Scene.Ids());

    public void MoveSelectionToMyFeet()
    {
        var ids = selection.All.ToHashSet();
        if (PlayerPosition is { } feet && Scene.FootingOf(ids) is { } footing)
        {
            Apply(scene => scene.Moved(ids, feet - footing));
        }
    }

    public void ArmBrush()
    {
        if (Brush is { } brush)
        {
            placement.Arm(brush.Owner, brush.Label, brush.PlaceAt);
        }
    }

    // Arms a click-to-place tool, or stops it when the same owner has it armed already.
    public void TogglePlacing(Brush brush)
    {
        Brush = brush;
        if (placement.IsArmedBy(brush.Owner))
        {
            placement.Disarm();
        }
        else
        {
            placement.Arm(brush.Owner, brush.Label, brush.PlaceAt);
        }
    }

    private void FollowTheScene()
    {
        var scene = Scene;
        if (ReferenceEquals(outlinedScene, scene))
        {
            return;
        }

        outlinedScene = scene;
        outline = Core.Studio.Outline.ItemsOf(scene, furnishings.NameOf);
        var present = scene.Ids();
        selection.Forget(id => !present.Contains(id));
    }
}
