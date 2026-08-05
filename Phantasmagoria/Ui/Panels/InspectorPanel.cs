using System.Numerics;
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
    YardLandEditor yardLand,
    StateEditor states,
    ZoneEditor zones,
    GoboPicker gobos,
    CoverEditor cover,
    SignEditor sign) : IStudioPanel
{
    private readonly LabelEditor labels = new(bench);
    private (Scene? Scene, int Changes) lightsFor;
    private HashSet<Guid> chosenLights = [];
    private SceneLight? firstChosenLight;
    private Brush? lookedPast;
    private const int NameLength = 64;

    public string Title => "Inspector";

    public FontAwesomeIcon Icon => FontAwesomeIcon.SlidersH;

    public PanelHome Home => PanelHome.Right;

    public void Draw()
    {
        if (bench.Drafting() is { } brush && !ReferenceEquals(brush, lookedPast))
        {
            DrawNext(brush);
            return;
        }

        var facts = bench.Facts;
        if (facts.IsEmpty || bench.IsLookingAtTheWholeScene)
        {
            DrawStage(facts);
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

        if (facts.Furnishings > 0 && ImGui.CollapsingHeader(facts.Furnishings == 1 ? "Furnishing" : $"Furnishings ({facts.Furnishings})###furnishings", ImGuiTreeNodeFlags.DefaultOpen))
        {
            DrawFurnishings();
        }

        if (cover.Takes(facts) && ImGui.CollapsingHeader("Picture", ImGuiTreeNodeFlags.DefaultOpen))
        {
            cover.Draw();
        }

        if (sign.Takes(facts) && ImGui.CollapsingHeader("Text", ImGuiTreeNodeFlags.DefaultOpen))
        {
            sign.Draw();
        }

        if (facts.Lights > 0 && ImGui.CollapsingHeader(facts.Lights == 1 ? "Light" : $"Lights ({facts.Lights})###lights", ImGuiTreeNodeFlags.DefaultOpen))
        {
            DrawLights();
        }

        if (facts is { IsSingle: true, Effects: 1 } && ImGui.CollapsingHeader("Effect", ImGuiTreeNodeFlags.DefaultOpen))
        {
            DrawEffect();
        }

        if (facts is { IsSingle: true, Zones: 1 })
        {
            if (ImGui.CollapsingHeader("Zone", ImGuiTreeNodeFlags.DefaultOpen))
            {
                zones.DrawShape();
            }

            if (ImGui.CollapsingHeader("Environment inside the zone", ImGuiTreeNodeFlags.DefaultOpen))
            {
                zones.DrawEnvironment();
            }
        }

        if (states.HasStatesFor(facts) && ImGui.CollapsingHeader("State", ImGuiTreeNodeFlags.DefaultOpen))
        {
            states.Draw();
        }

        if (ImGui.CollapsingHeader("Group", ImGuiTreeNodeFlags.DefaultOpen))
        {
            grouping.Draw(facts);
        }

        if (facts is { IsSingle: true, Zones: 0 } && ImGui.CollapsingHeader("Array: repeat this item"))
        {
            array.Draw(facts);
        }
    }

    // While something is on the pointer, the inspector sets up the next one, and each one placed comes out that way.
    private void DrawNext(Brush brush)
    {
        Kit.Icon(FontAwesomeIcon.Crosshairs, Palette.Accent);
        ImGui.SameLine();
        ImGui.TextWrapped($"Next: {brush.Label}");
        Kit.MutedWrapped("Set it up here, then click in the world. Everything you place from now on comes out like this.");
        if (Kit.Button("Show the selection", "Look at what's selected instead. Picking something new to place brings this back."))
        {
            lookedPast = brush;
        }

        var draft = bench.Draft;
        if (brush.Drafts != Drafted.Nothing && ImGui.CollapsingHeader("Placing", ImGuiTreeNodeFlags.DefaultOpen))
        {
            using var grid = new PropertyGrid("next");
            if (grid.Shown)
            {
                draft = DrawDraft(brush.Drafts, brush.CanBeSolid, draft);
            }
        }

        if (draft != bench.Draft)
        {
            bench.Draft = draft;
        }

        if (brush.Settings is { } settings && ImGui.CollapsingHeader(brush.SettingsTitle, ImGuiTreeNodeFlags.DefaultOpen))
        {
            settings();
        }

        if (!draft.IsPlain && Kit.Button("Reset", "Put these settings back how they started."))
        {
            bench.Draft = PlacingDraft.Plain;
        }
    }

    private static PlacingDraft DrawDraft(Drafted drafts, bool canBeSolid, PlacingDraft draft)
    {
        if (drafts >= Drafted.NameAndLift)
        {
            var name = draft.Name;
            PropertyGrid.Row("Name", "What it's called in the outliner. Leave it empty to use the usual name.");
            ImGui.InputTextWithHint("##name", "The usual name", ref name, NameLength);
            draft = draft with { Name = name };
        }

        var lift = draft.Lift;
        PropertyGrid.Row("Height", "How far above the spot you click it goes, in metres.");
        ImGui.DragFloat("##lift", ref lift, 0.02f, -10f, 10f, "%.2f m");
        draft = draft with { Lift = lift };
        if (drafts < Drafted.Everything)
        {
            return draft;
        }

        var turn = new Vector2(draft.Tilt, draft.Roll);
        PropertyGrid.Row("Tilt and roll", "Degrees. Ctrl+scroll sets the facing.");
        ImGui.DragFloat2("##tilt", ref turn, 0.5f, -180f, 180f, "%.1f°");
        var scale = draft.Scale.X;
        PropertyGrid.Row("Scale", "How big it is compared to normal. Once it's placed, you can stretch it one way in the Transform section.");
        ImGui.DragFloat("##scale", ref scale, 0.01f, 0.05f, 20f, "%.2f");
        var solid = draft.Solid;
        if (canBeSolid)
        {
            PropertyGrid.Row("Solid", "On, it blocks movement for guests who allow it. Off, people walk through it.");
            ImGui.Checkbox("##solid", ref solid);
        }

        return draft with { Tilt = turn.X, Roll = turn.Y, Scale = new Vector3(Math.Clamp(scale, 0.05f, 20f)), Solid = solid };
    }

    private void DrawSelectionHeading(SelectionFacts facts)
    {
        var single = facts.IsSingle && bench.Selection.Selected is { } chosen ? bench.Scene.Furnishings.Find(item => item.Id == chosen) : null;
        var icon = facts.IsSingle
            ? facts.Lights == 1 ? FontAwesomeIcon.Lightbulb : facts.Effects == 1 ? FontAwesomeIcon.Magic : facts.Zones == 1 ? FontAwesomeIcon.Bullseye : single is { } item ? OutlinerPanel.IconOf(item.Model) : FontAwesomeIcon.Couch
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
                allLocked ? "Unlock, so it can be moved, changed and deleted again" : "Lock: it can't be moved, changed or deleted until you unlock it",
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
        if (Kit.IconButton(FontAwesomeIcon.Times, "Clear the selection, to see the scene's own settings and environment"))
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

        if (GoboCatalogue.Takes(light.Shape))
        {
            PropertyGrid.Row("Pattern", "A mask the light projects onto floors and walls, such as a stained glass window or dappled leaves, or a picture your group uploaded on the website. Spot and flat lights only.");
            if (gobos.Draw(light.Gobo, light.Picture) is { } pattern)
            {
                bench.Apply(scene => scene.Relit(ids, each => GoboCatalogue.Takes(each.Shape) ? each with { Gobo = pattern.Gobo, Picture = pattern.Picture } : each));
            }
        }
    }

    private void DrawFurnishings()
    {
        var selection = bench.Selection;
        if (bench.Scene.SolidityOf(selection.All) is not { } solidity)
        {
            return;
        }

        using var grid = new PropertyGrid("furnishing");
        if (!grid.Shown)
        {
            return;
        }

        PropertyGrid.Row(
            "Solid",
            "Off, people walk through it. On, it blocks movement for guests who allow it. "
            + "Only you and your guests see it, so other players may see someone standing on nothing.");
        var solid = solidity == Solidity.All;
        ImGuiP.PushItemFlag(ImGuiItemFlags.MixedValue, solidity == Solidity.Some);
        var clicked = ImGui.Checkbox("##solid", ref solid);
        ImGuiP.PopItemFlag();
        if (clicked)
        {
            var ids = selection.All.ToHashSet();
            bench.Apply(scene => scene.MadeSolid(ids, solid));
        }
    }

    private void DrawEffect()
    {
        if (bench.Selection.Selected is { } id && bench.Scene.Effects.Find(effect => effect.Id == id) is { } effect)
        {
            ImGui.TextWrapped(bench.Effects?.NameOf(effect.Path) ?? effect.Path);
            Kit.Tip("What this effect looks like and which abilities or statuses play it, as far as the game says.");
            Kit.MutedWrapped(effect.Path);
            Kit.Tip("The game file this effect plays. An effect only has a position. You can't turn or scale it.");
        }
    }

    private void DrawStage(SelectionFacts facts)
    {
        Kit.Icon(FontAwesomeIcon.Home, Palette.Accent);
        ImGui.SameLine();
        ImGui.TextWrapped(bench.Stage is { } stage ? StageTitle.Of(stage.Location) : "Not in a house");
        if (facts.IsEmpty)
        {
            Kit.MutedWrapped("Nothing's selected, so these are the whole scene's settings. Select an item in the outliner to see its properties.");
        }
        else if (Kit.Button("Back to the selection", $"Show {facts.Describe()} again."))
        {
            bench.LookAtTheSelection();
        }

        if (ImGui.CollapsingHeader("Environment", ImGuiTreeNodeFlags.DefaultOpen))
        {
            environment.Draw();
        }

        if (yardLand.Applies)
        {
            if (yardLand.HasJustStrayed())
            {
                ImGui.SetNextItemOpen(true);
            }

            if (ImGui.CollapsingHeader("Yard area"))
            {
                yardLand.Draw();
            }
        }

        if (ImGui.CollapsingHeader("Whole scene"))
        {
            var scene = bench.Scene;
            Kit.Muted($"{Counted.Of(scene.Furnishings.Count, "furnishing")}, {Counted.Of(scene.Lights.Count, "light")}, {Counted.Of(scene.Effects.Count, "effect")}, {Counted.Of(scene.Zones.Count, "zone")}");
            if (Confirm.Button(
                    "Clear this scene",
                    "Removes everything: furnishings, text, pictures, models, lights, effects, zones, the environment, cues and tempo.",
                    "Clear the scene",
                    whyNot: scene.IsEmpty ? "Already empty." : null))
            {
                bench.Apply(_ => Scene.Empty);
            }
        }
    }
}
