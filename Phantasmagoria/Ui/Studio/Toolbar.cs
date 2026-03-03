using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

internal sealed class Toolbar(
    Workbench bench,
    TableauSharing sharing,
    LanternLink link,
    PanicLatch panic,
    CrashMarker crashMarker,
    Action openSettings,
    Action openPlaybill)
{
    private const string SharingMenu = "sharing";
    private const string SnapMenu = "snapping";
    private const string RestoreLabel = "Restore the real world";
    private const string AllowLabel = "Allow scenes again";

    public void Draw()
    {
        DrawHistory();
        Kit.RowDivider();
        DrawTools();
        Kit.RowDivider();
        DrawSnapping();
        DrawRightHandSide();
        DrawSharingMenu();
    }

    private void DrawHistory()
    {
        if (Kit.IconButton(FontAwesomeIcon.Undo, Shortcuts.WithShortcut("Undo", StudioCommand.Undo), bench.Editor.CanUndo ? null : "Nothing to undo."))
        {
            bench.Undo();
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Redo, Shortcuts.WithShortcut("Redo", StudioCommand.Redo), bench.Editor.CanRedo ? null : "Nothing to redo."))
        {
            bench.Redo();
        }
    }

    private void DrawTools()
    {
        var selection = bench.Selection;
        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.MousePointer, "Select: no handle is shown in the world", lit: !selection.GizmoShown))
        {
            selection.GizmoShown = false;
        }

        DrawGizmoTool(FontAwesomeIcon.ArrowsAlt, "Move the selection with a handle in the world", GizmoAction.Move);
        DrawGizmoTool(FontAwesomeIcon.SyncAlt, "Turn the selection with a handle in the world", GizmoAction.Turn);
        DrawGizmoTool(FontAwesomeIcon.ExpandArrowsAlt, "Scale a furnishing with a handle in the world", GizmoAction.Scale);

        Kit.NextInRow(Kit.IconButtonWidth);
        var placing = bench.Brush is { } brush && bench.Placement.IsArmedBy(brush.Owner);
        var placeTip = placing ? $"Stop placing {bench.Brush?.Label} (Esc)" : bench.Brush is null ? "Place by clicking in the world" : $"Place {bench.Brush.Label} by clicking in the world";
        if (Kit.IconButton(FontAwesomeIcon.Crosshairs, placeTip, bench.Brush is null ? "Choose something in a browser first." : null, lit: placing))
        {
            if (placing)
            {
                bench.Placement.Disarm();
            }
            else
            {
                bench.ArmBrush();
            }
        }

        Kit.NextInRow(Kit.IconButtonWidth);
        var tip = selection.AlongWorldAxes ? "World axes. Click for the item's own." : "Item's own axes. Click for world axes.";
        if (Kit.IconButton(FontAwesomeIcon.Globe, tip, lit: selection.AlongWorldAxes))
        {
            selection.AlongWorldAxes = !selection.AlongWorldAxes;
        }
    }

    private void DrawGizmoTool(FontAwesomeIcon icon, string tip, GizmoAction action)
    {
        var selection = bench.Selection;
        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(icon, tip, lit: selection.GizmoShown && selection.Action == action))
        {
            (selection.GizmoShown, selection.Action) = (true, action);
        }
    }

    private void DrawSnapping()
    {
        var snapping = bench.Layouts.Layout.Snapping;
        Kit.NextInRow(Kit.IconButtonWidth * 2f);
        var summary = $"move {snapping.MoveStep:0.##}, turn {snapping.TurnDegrees:0}°, scale {snapping.ScaleStep:0.##}";
        if (Kit.IconButton(FontAwesomeIcon.Magnet, snapping.IsOn ? $"Snapping on ({summary})" : $"Snapping off ({summary})", lit: snapping.IsOn))
        {
            bench.Layouts.Change(layout => layout with { Snapping = snapping with { IsOn = !snapping.IsOn } });
        }

        ImGui.SameLine(0f, 0f);
        if (Kit.IconButton(FontAwesomeIcon.CaretDown, "Choose the snapping steps", bare: true))
        {
            ImGui.OpenPopup(SnapMenu);
        }

        using var menu = ImRaii.Popup(SnapMenu);
        if (!menu)
        {
            return;
        }

        Kit.Heading("Snapping steps");
        if (StepCombo("Move", Snapping.MoveSteps, snapping.MoveStep, "0.##") is { } move)
        {
            bench.Layouts.Change(layout => layout with { Snapping = snapping with { MoveStep = move } });
        }

        if (StepCombo("Turn", Snapping.TurnSteps, snapping.TurnDegrees, "0°") is { } turn)
        {
            bench.Layouts.Change(layout => layout with { Snapping = snapping with { TurnDegrees = turn } });
        }

        if (StepCombo("Scale", Snapping.ScaleSteps, snapping.ScaleStep, "0.##") is { } scale)
        {
            bench.Layouts.Change(layout => layout with { Snapping = snapping with { ScaleStep = scale } });
        }
    }

    private static float? StepCombo(string name, IReadOnlyList<float> steps, float current, string format)
    {
        ImGui.AlignTextToFramePadding();
        Kit.Muted(name);
        ImGui.SameLine(Kit.Scaled(64f));
        ImGui.SetNextItemWidth(Kit.Scaled(90f));
        using var combo = ImRaii.Combo($"##{name}", current.ToString(format));
        if (!combo)
        {
            return null;
        }

        float? chosen = null;
        foreach (var step in steps)
        {
            if (ImGui.Selectable(step.ToString(format), step == current))
            {
                chosen = step;
            }
        }

        return chosen;
    }

    private void DrawRightHandSide()
    {
        var restoring = panic.IsEngaged || crashMarker.PreviousSessionEndedWhileLive;
        var panicLabel = restoring ? AllowLabel : RestoreLabel;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var width = Kit.IconButtonWidth * 4f
            + Kit.IconTextButtonWidth(FontAwesomeIcon.CloudUploadAlt, "Publish")
            + Kit.IconTextButtonWidth(FontAwesomeIcon.PowerOff, panicLabel)
            + spacing * 5f;

        ImGui.SameLine();
        var room = ImGui.GetContentRegionAvail().X;
        if (room >= width)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + room - width);
        }
        else
        {
            ImGui.NewLine();
        }

        DrawLiveToggle();
        ImGui.SameLine();
        DrawPublish();
        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Cloud, "Sharing: where this stage stands with Lantern"))
        {
            ImGui.OpenPopup(SharingMenu);
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.TicketAlt, "Playbill: what the audience sees and agrees to"))
        {
            openPlaybill();
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Cog, "Settings, Lantern account and diagnostics"))
        {
            openSettings();
        }

        ImGui.SameLine();
        if (restoring)
        {
            if (Kit.IconTextButton(FontAwesomeIcon.Play, AllowLabel, "Scenes are held back. Click to show them again. Also: /phantasm on", colour: Palette.Base, fill: Palette.Good))
            {
                panic.Release();
                crashMarker.AcknowledgeCrash();
            }
        }
        else if (Kit.IconTextButton(FontAwesomeIcon.PowerOff, RestoreLabel, "Removes everything Phantasmagoria shows you, at once. Your scene is kept. Also: /phantasm off", colour: Palette.Base, fill: Palette.Bad))
        {
            panic.Engage();
        }
    }

    private void DrawLiveToggle()
    {
        var mayPublish = sharing.Stage is { MayPublish: true };
        var editLive = link.Settings.EditLive;
        var tip = editLive
            ? "Edit live is on: everyone present sees each change as you make it. Click to work privately until you publish."
            : "Edit live is off: your changes stay private until you publish. Click to show each change to everyone present as you make it.";
        if (Kit.IconButton(FontAwesomeIcon.BroadcastTower, tip, mayPublish ? null : WhyNotShared(), lit: mayPublish && editLive, colour: sharing.IsEditingLive ? Palette.Good : null))
        {
            link.EditLive(!editLive);
        }
    }

    private void DrawPublish()
    {
        var label = sharing.Stage is { } stage ? SharingPhrases.PublishLabel(stage, sharing.Standing, bench.Scene.IsEmpty) : null;
        var whyNot = WhyNotShared()
            ?? (sharing.IsBusy ? "Asking Lantern…" : null)
            ?? (label is null ? sharing.Standing == Standing.InStep ? "Everything here is already published." : "There is nothing here to publish yet." : null);
        if (!Kit.IconTextButton(FontAwesomeIcon.CloudUploadAlt, "Publish", label, whyNot, colour: whyNot is null ? Palette.Accent : null))
        {
            return;
        }

        if (sharing.Standing == Standing.NewerOnLantern)
        {
            ImGui.OpenPopup(SharingMenu);
        }
        else
        {
            sharing.Publish();
        }
    }

    private string? WhyNotShared() => sharing.Stage switch
    {
        null => "This stage is not a venue of one of your troupes. Register it in Settings, on the Lantern tab.",
        { MayPublish: false } => "Only the hosts of this venue can publish here.",
        _ => null,
    };

    private void DrawSharingMenu()
    {
        using var menu = ImRaii.Popup(SharingMenu);
        if (!menu)
        {
            return;
        }

        ImGui.PushTextWrapPos(Kit.Scaled(380f));
        try
        {
            if (sharing.Stage is not { } stage)
            {
                Kit.Heading("Not shared");
                ImGui.TextUnformatted("This stage is not a venue of one of your troupes, so only you see what you build here.");
                if (ImGui.Button("Open Lantern settings"))
                {
                    openSettings();
                    ImGui.CloseCurrentPopup();
                }

                return;
            }

            Kit.Heading(stage.VenueName);
            ImGui.TextUnformatted(SharingPhrases.Standing(stage, sharing.Standing, sharing.IsBusy, sharing.IsEditingLive, sharing.LatestOnLantern));
            Kit.Muted(SharingPhrases.LiveLine(sharing.IsLive, stage.MayPublish, sharing.Audience));
            if (sharing.Notice is { } notice)
            {
                ImGui.TextColored(Palette.Caution, notice);
            }

            ImGui.Spacing();
            DrawSharingActions(stage);
        }
        finally
        {
            ImGui.PopTextWrapPos();
        }
    }

    private void DrawSharingActions(SharedStage stage)
    {
        var busy = sharing.IsBusy ? "Asking Lantern…" : null;
        var standing = sharing.Standing;
        if (SharingPhrases.PublishLabel(stage, standing, bench.Scene.IsEmpty) is { } publish)
        {
            var published = standing == Standing.NewerOnLantern
                ? Confirm.Button(publish, $"Revision {sharing.LatestOnLantern} was published by someone else. Publishing yours replaces it for everyone.", "Publish mine", whyNot: busy)
                : Kit.Button(publish, whyNot: busy, colour: Palette.Accent);
            if (published)
            {
                sharing.Publish();
            }

            ImGui.SameLine();
        }

        if (SharingPhrases.MayReturnToThePublishedVersion(standing))
        {
            if (Confirm.Button("Return to the published version", "Your unpublished changes to this stage will be discarded.", "Discard my changes", whyNot: busy))
            {
                sharing.ReturnToThePublishedVersion();
            }

            ImGui.SameLine();
        }

        if (Kit.Button("Check again", "Ask Lantern whether a newer version has been published.", busy))
        {
            sharing.CheckAgain();
        }
    }
}
