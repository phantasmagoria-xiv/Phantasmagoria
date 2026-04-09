using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Panels.Inspector;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// The properties of what is selected. With nothing selected, the properties of the stage itself.
internal sealed class InspectorPanel(
    Workbench bench,
    TransformEditor transform,
    GroupingEditor grouping,
    ArrayEditor array,
    EnvironmentEditor environment,
    ReachEditor reach) : IStudioPanel
{
    private readonly LabelEditor labels = new(bench);
    private (Scene? Scene, int Changes) lightsFor;
    private HashSet<Guid> chosenLights = [];
    private SceneLight? firstChosenLight;

    public string Title => "Inspector";

    public FontAwesomeIcon Icon => FontAwesomeIcon.SlidersH;

    public PanelHome Home => PanelHome.Right;

    public void Draw()
    {
        var facts = bench.Facts;
        if (facts.IsEmpty)
        {
            DrawStage();
            return;
        }

        DrawSelectionHeading(facts);
        DrawActions();
        if (bench.ShowsWhatHostsWrote && ImGui.CollapsingHeader(facts.IsSingle ? "Name and notes" : "Names and tags", ImGuiTreeNodeFlags.DefaultOpen))
        {
            labels.Draw(facts);
        }

        if (ImGui.CollapsingHeader("Transform", ImGuiTreeNodeFlags.DefaultOpen))
        {
            transform.Draw(facts);
        }

        if (facts.Lights > 0 && ImGui.CollapsingHeader(facts.Lights == 1 ? "Light" : $"Lights ({facts.Lights})###lights", ImGuiTreeNodeFlags.DefaultOpen))
        {
            DrawLights();
        }

        if (facts is { IsSingle: true, Effects: 1 } && ImGui.CollapsingHeader("Effect", ImGuiTreeNodeFlags.DefaultOpen))
        {
            DrawEffect();
        }

        if (ImGui.CollapsingHeader("Group", ImGuiTreeNodeFlags.DefaultOpen))
        {
            grouping.Draw(facts);
        }

        if (facts.IsSingle && ImGui.CollapsingHeader("Array: repeat this item"))
        {
            array.Draw(facts);
        }
    }

    private void DrawSelectionHeading(SelectionFacts facts)
    {
        var icon = facts.IsSingle
            ? facts.Lights == 1 ? FontAwesomeIcon.Lightbulb : facts.Effects == 1 ? FontAwesomeIcon.Magic : FontAwesomeIcon.Couch
            : FontAwesomeIcon.ObjectGroup;
        Kit.Icon(icon, Palette.Accent);
        ImGui.SameLine();
        ImGui.TextWrapped(facts.IsSingle && bench.Selection.Selected is { } id ? bench.LabelOf(id) : facts.Describe());
    }

    private void DrawActions()
    {
        var selection = bench.Selection;
        if (Kit.IconButton(FontAwesomeIcon.StreetView, "Move to my feet", bench.PlayerPosition is null ? "Log in to a character first." : null))
        {
            bench.MoveSelectionToMyFeet();
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Clone, Shortcuts.WithShortcut("Duplicate", StudioCommand.DuplicateSelection)))
        {
            bench.DuplicateSelection();
        }

        ImGui.SameLine();
        var allHidden = selection.All.All(bench.Kept.Hidden.Contains);
        if (Kit.IconButton(
                allHidden ? FontAwesomeIcon.EyeSlash : FontAwesomeIcon.Eye,
                Shortcuts.WithShortcut(allHidden ? "Show again" : "Hide for you. Guests still see it", StudioCommand.HideOrShowSelection),
                lit: allHidden))
        {
            bench.HideOrShowSelection();
        }

        ImGui.SameLine();
        var allLocked = selection.All.All(selection.Locked.Contains);
        if (Kit.IconButton(
                allLocked ? FontAwesomeIcon.Lock : FontAwesomeIcon.LockOpen,
                allLocked ? "Unlock, so the gizmo can move it again" : "Lock where it stands: the gizmo will not move it",
                lit: allLocked))
        {
            bench.LockOrUnlock([.. selection.All]);
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Trash, Shortcuts.WithShortcut("Delete", StudioCommand.DeleteSelection), colour: Palette.Bad))
        {
            bench.DeleteSelection();
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Times, "Select nothing, to see the stage and its environment"))
        {
            selection.Select([]);
        }
    }

    private void DrawLights()
    {
        var selection = bench.Selection;
        if (!ReferenceEquals(lightsFor.Scene, bench.Scene) || lightsFor.Changes != selection.Changes)
        {
            lightsFor = (bench.Scene, selection.Changes);
            chosenLights = bench.Scene.Lights.Where(light => selection.All.Contains(light.Id)).Select(light => light.Id).ToHashSet();
            firstChosenLight = bench.Scene.Lights.Find(light => selection.All.Contains(light.Id));
        }

        if (firstChosenLight is not { } light)
        {
            return;
        }

        using var grid = new PropertyGrid("light");
        if (!grid.Shown)
        {
            return;
        }

        var ids = chosenLights;
        var shape = LightControls.Shape(light.Shape);
        if (shape != light.Shape)
        {
            bench.Apply(scene => scene.Relit(ids, each => each with { Shape = shape }));
        }

        var look = LightControls.Look(light.Look);
        if (look != light.Look)
        {
            bench.Apply(scene => scene.Relit(ids, each => each with { Look = each.Look.Carrying(light.Look, look) }), gesture: $"light look {selection.Changes}");
        }

        var animation = LightControls.Animation(light.Animation);
        if (animation != light.Animation)
        {
            bench.Apply(scene => scene.Relit(ids, each => each with { Animation = each.Animation.Carrying(light.Animation, animation) }), gesture: $"light animation {selection.Changes}");
        }
    }

    private void DrawEffect()
    {
        if (bench.Selection.Selected is { } id && bench.Scene.Effects.Find(effect => effect.Id == id) is { } effect)
        {
            Kit.MutedWrapped(effect.Path);
            Kit.Tip("The game file this effect plays. An effect has a position only: it cannot be turned or scaled.");
        }
    }

    private void DrawStage()
    {
        Kit.Icon(FontAwesomeIcon.Home, Palette.Accent);
        ImGui.SameLine();
        ImGui.TextWrapped(bench.Stage is { } stage ? StageTitle.Of(stage.Location) : "No stage here");
        Kit.MutedWrapped("Nothing is selected, so this is the stage itself. Select an item in the outliner to see its properties.");

        if (ImGui.CollapsingHeader("Environment", ImGuiTreeNodeFlags.DefaultOpen))
        {
            environment.Draw();
        }

        if (ImGui.CollapsingHeader("Yard reach"))
        {
            reach.Draw();
        }

        if (ImGui.CollapsingHeader("Whole stage"))
        {
            var scene = bench.Scene;
            Kit.Muted($"{scene.Furnishings.Count} furnishings, {scene.Lights.Count} lights, {scene.Effects.Count} effects");
            if (Confirm.Button(
                    "Clear this stage",
                    "Everything on this stage will be removed: furnishings, lights, effects, the environment and the yard anchor. Undo brings it back.",
                    "Clear the stage",
                    whyNot: scene.IsEmpty ? "The stage is empty already." : null))
            {
                bench.Apply(_ => Scene.Empty);
            }
        }
    }
}
