using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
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
    AnchorEditor anchor,
    StageSettings stageSettings,
    StateEditor states,
    ZoneEditor zones,
    LightEditor lights,
    CoverEditor cover,
    SignEditor sign,
    FurnishingEditor furnishings,
    EffectEditor effects) : IStudioPanel
{
    private readonly LabelEditor labels = new(bench);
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
            furnishings.Draw();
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
            lights.Draw();
        }

        if (facts.Effects > 0 && ImGui.CollapsingHeader(facts.Effects == 1 ? "Effect" : $"Effects ({facts.Effects})###effects", ImGuiTreeNodeFlags.DefaultOpen))
        {
            effects.Draw();
        }

        if (facts is { IsSingle: true, Zones: 1 })
        {
            if (ImGui.CollapsingHeader("Zone", ImGuiTreeNodeFlags.DefaultOpen))
            {
                zones.DrawShape();
            }

            if (ImGui.CollapsingHeader("Content", ImGuiTreeNodeFlags.DefaultOpen))
            {
                zones.DrawContent();
            }

            if (ImGui.CollapsingHeader("Environment inside the zone", ImGuiTreeNodeFlags.DefaultOpen))
            {
                zones.DrawEnvironment();
            }
        }

        if (facts.CanBeZoned && (!bench.Scene.Zones.IsEmpty || facts.AnyIsZoned) && ImGui.CollapsingHeader("Shown in", ImGuiTreeNodeFlags.DefaultOpen))
        {
            zones.DrawShownIn(facts);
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
        Kit.MutedWrapped("Set it up, then click in the world.");
        if (Kit.Button("Show the selection", "Picking something new to place brings this back."))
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

        if (!draft.IsPlain && Kit.Button("Reset"))
        {
            bench.Draft = PlacingDraft.Plain;
        }
    }

    private static PlacingDraft DrawDraft(Drafted drafts, bool canBeSolid, PlacingDraft draft)
    {
        if (drafts >= Drafted.NameAndLift)
        {
            var name = draft.Name;
            PropertyGrid.Row("Name", "Its name in the outliner.");
            ImGui.InputTextWithHint("##name", "The usual name", ref name, NameLength);
            draft = draft with { Name = name };
        }

        var lift = draft.Lift;
        PropertyGrid.Row("Height", "Metres above the clicked spot.");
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
        PropertyGrid.Row("Scale", "Stretch it one way later, in Transform.");
        ImGui.DragFloat("##scale", ref scale, 0.01f, 0.05f, 20f, "%.2f");
        var solid = draft.Solid;
        if (canBeSolid)
        {
            PropertyGrid.Row("Solid", "Blocks movement for guests who allow it.");
            ImGui.Checkbox("##solid", ref solid);
        }

        return draft with { Tilt = turn.X, Roll = turn.Y, Scale = new Vector3(Math.Clamp(scale, 0.05f, 20f)), Solid = solid };
    }

    private void DrawSelectionHeading(SelectionFacts facts)
    {
        Kit.Icon(IconOf(facts, bench), Palette.Accent);
        ImGui.SameLine();
        ImGui.TextWrapped(facts.IsSingle && bench.Selection.Selected is { } id ? bench.LabelOf(id) : facts.Describe());
    }

    public static FontAwesomeIcon IconOf(SelectionFacts facts, Workbench bench)
    {
        var single = facts.IsSingle && bench.Selection.Selected is { } chosen ? bench.Scene.Furnishings.Find(item => item.Id == chosen) : null;
        return facts.IsSingle
            ? facts.Lights == 1 ? FontAwesomeIcon.Lightbulb : facts.Effects == 1 ? FontAwesomeIcon.Magic : facts.Zones == 1 ? FontAwesomeIcon.Bullseye : single is { } item ? OutlinerPanel.IconOf(item.Model) : FontAwesomeIcon.Couch
            : FontAwesomeIcon.ObjectGroup;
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
                allLocked ? "Unlock" : "Lock against moves, changes and deleting",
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
        if (Kit.IconButton(FontAwesomeIcon.Times, "Clear the selection: show the scene's settings"))
        {
            selection.Select([]);
        }
    }

    private void DrawStage(SelectionFacts facts)
    {
        Kit.Icon(FontAwesomeIcon.Home, Palette.Accent);
        ImGui.SameLine();
        ImGui.TextWrapped(bench.Stage is { } stage ? StageTitle.Of(stage.Location) : "Not in a house");
        if (facts.IsEmpty)
        {
            Kit.MutedWrapped("Nothing selected: scene settings.");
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

        // A house of one of the player's groups, or an anchor: its name, who sees it and its listing.
        if (stageSettings.Here is not null && ImGui.CollapsingHeader("This stage", ImGuiTreeNodeFlags.DefaultOpen))
        {
            stageSettings.DrawHere();
        }

        if (bench.Site is not null && ImGui.CollapsingHeader("Projection Anchor", ImGuiTreeNodeFlags.DefaultOpen))
        {
            anchor.DrawManage();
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
