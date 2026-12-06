using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// Read left to right: is it saved here, what do guests see, and what the Studio last had to say.
// In brief it is the same signs as icons, with the words on hover, and what the Studio says is left to whoever shows it.
internal sealed class StandingLine(Workbench bench, TableauSharing sharing, LiveStateController liveState)
{
    public void Draw(bool brief = false)
    {
        ImGui.AlignTextToFramePadding();
        if (bench.Stage is null)
        {
            if (!brief)
            {
                Kit.Muted("Not in a house");
            }

            return;
        }

        if (liveState.SuspendReasons != SuspendReasons.None)
        {
            const string WhilePaused = "Nothing shows meanwhile. Your scene is kept.";
            var paused = $"Paused: {PlainWords.Of(liveState.SuspendReasons)}";
            if (brief)
            {
                Labelled(FontAwesomeIcon.Pause, Palette.Caution, paused, WhilePaused, brief);
            }
            else
            {
                ImGui.TextColored(Palette.Caution, paused);
                Kit.Tip(WhilePaused);
            }

            Dot(brief);
        }

        if (bench.IsClosed)
        {
            if (brief)
            {
                Labelled(FontAwesomeIcon.Lock, Palette.Muted, "Only hosts can edit here", null, brief);
            }
            else
            {
                Kit.Muted("Only hosts can edit here");
            }

            return;
        }

        var saved = !bench.HasUnsavedChanges;
        Labelled(
            FontAwesomeIcon.Save,
            saved ? Palette.Good : Palette.Muted,
            saved ? "Saved on this PC" : "Saving…",
            "Saved on this computer as you go. This doesn't share it.",
            brief);
        Dot(brief);
        DrawPublished(brief);
        DrawOffThePlot(brief);
        DrawSceneryLoading(brief);

        if (!brief && bench.Notice is { } notice)
        {
            Dot(brief);
            var fitted = Kit.Fitted(notice.Text, ImGui.GetContentRegionAvail().X);
            ImGui.TextColored(notice.IsBad ? Palette.Bad : Palette.Accent, fitted);
            Kit.Tip(fitted == notice.Text ? null : notice.Text);
        }
    }

    private void DrawPublished(bool brief)
    {
        if (sharing.Stage is not { } shared)
        {
            Labelled(
                FontAwesomeIcon.UserLock,
                Palette.Muted,
                "Only you see this",
                "Not a stage of your groups. To share it, register it in Settings, Lantern tab.",
                brief);
            return;
        }

        var standing = sharing.Standing;
        var inStep = standing == Core.Lantern.Standing.InStep;
        var words = sharing.IsBusy ? "Checking with Lantern…" : SharingPhrases.WhoSees(standing, sharing.IsEditingLive, shared.MayPublish, sharing.LatestOnLantern);
        var publish = SharingPhrases.PublishLabel(shared, standing, bench.Scene.IsEmpty);
        Labelled(
            FontAwesomeIcon.Users,
            sharing.IsBusy ? Palette.Muted : inStep ? Palette.Text : Palette.Caution,
            words,
            SharingPhrases.Standing(shared, standing, sharing.IsBusy, sharing.IsEditingLive, sharing.LatestOnLantern)
                + (publish is null ? string.Empty : $"\n\nShare with \"{publish}\"."),
            brief);
    }

    // What a yard holds off its plot is hidden from everyone, so it is pointed out wherever the host is looking.
    private void DrawOffThePlot(bool brief)
    {
        if (bench.Land is not { } land || land.OffTheLand(bench.Scene).ToList() is not { Count: > 0 } off)
        {
            return;
        }

        Dot(brief);
        ImGui.TextColored(Palette.Caution, $"{off.Count} off the plot");
        Kit.Tip("Hidden from everyone and left out of publishing. Click to select them.");
        if (ImGui.IsItemClicked())
        {
            bench.Selection.Select(off);
        }
    }

    private void DrawSceneryLoading(bool brief)
    {
        if (bench.SceneryLoading is not (> 0 and var loading))
        {
            return;
        }

        Dot(brief);
        Labelled(
            FontAwesomeIcon.Hourglass,
            Palette.Muted,
            $"Loading scenery: {loading}",
            "Still loading from the game's files.",
            brief);
    }

    private static void Labelled(FontAwesomeIcon icon, System.Numerics.Vector4 colour, string text, string? tip, bool brief)
    {
        Kit.Icon(icon, colour);
        if (brief)
        {
            Kit.Tip(tip is null ? text : $"{text}\n{tip}");
            return;
        }

        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.TextColored(colour, text);
        Kit.Tip(tip);
    }

    private static void Dot(bool brief)
    {
        ImGui.SameLine();
        if (!brief)
        {
            Kit.Muted("·");
            ImGui.SameLine();
        }
    }
}
