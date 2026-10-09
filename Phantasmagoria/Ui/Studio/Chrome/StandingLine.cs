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
internal sealed class StandingLine(Workbench bench, TableauSharing sharing, LiveStateController liveState)
{
    public void Draw()
    {
        ImGui.AlignTextToFramePadding();
        if (bench.Stage is null)
        {
            Kit.Muted("Not in a house");
            return;
        }

        if (liveState.SuspendReasons != SuspendReasons.None)
        {
            ImGui.TextColored(Palette.Caution, $"Paused: {PlainWords.Of(liveState.SuspendReasons)}");
            Kit.Tip("Phantasmagoria shows nothing while this lasts. Your scene is kept.");
            Dot();
        }

        if (bench.IsClosed)
        {
            Kit.Muted("Only hosts can edit here");
            return;
        }

        var saved = !bench.HasUnsavedChanges;
        Labelled(FontAwesomeIcon.Save, saved ? Palette.Good : Palette.Muted, saved ? "Saved on this PC" : "Saving…");
        Kit.Tip("Your work is saved on this computer as you go. This doesn't share it: the next part shows what guests see.");
        Dot();
        DrawPublished();
        DrawOffThePlot();
        DrawSceneryLoading();

        if (bench.Notice is { } notice)
        {
            Dot();
            var fitted = Kit.Fitted(notice.Text, ImGui.GetContentRegionAvail().X);
            ImGui.TextColored(notice.IsBad ? Palette.Bad : Palette.Accent, fitted);
            Kit.Tip(fitted == notice.Text ? null : notice.Text);
        }
    }

    private void DrawPublished()
    {
        if (sharing.Stage is not { } shared)
        {
            Labelled(FontAwesomeIcon.UserLock, Palette.Muted, "Only you see this");
            Kit.Tip("This house isn't a venue of one of your groups, so nobody else sees it. To share it, register it in Settings, on the Lantern tab.");
            return;
        }

        var standing = sharing.Standing;
        var inStep = standing == Core.Lantern.Standing.InStep;
        var words = sharing.IsBusy ? "Checking with Lantern…" : SharingPhrases.WhoSees(standing, sharing.IsEditingLive, shared.MayPublish, sharing.LatestOnLantern);
        Labelled(FontAwesomeIcon.Users, sharing.IsBusy ? Palette.Muted : inStep ? Palette.Text : Palette.Caution, words);
        var publish = SharingPhrases.PublishLabel(shared, standing, bench.Scene.IsEmpty);
        Kit.Tip(SharingPhrases.Standing(shared, standing, sharing.IsBusy, sharing.IsEditingLive, sharing.LatestOnLantern)
            + (publish is null ? string.Empty : $"\n\nTo share your changes, use \"{publish}\" at the top of the studio."));
    }

    // What a yard holds off its plot is hidden from everyone, so it is pointed out wherever the host is looking.
    private void DrawOffThePlot()
    {
        if (bench.Land is not { } land || land.OffTheLand(bench.Scene).ToList() is not { Count: > 0 } off)
        {
            return;
        }

        Dot();
        ImGui.TextColored(Palette.Caution, $"{off.Count} off the plot");
        Kit.Tip("Hidden from everyone and left out of publishing. Click to select them.");
        if (ImGui.IsItemClicked())
        {
            bench.Selection.Select(off);
        }
    }

    private void DrawSceneryLoading()
    {
        if (bench.SceneryLoading is not (> 0 and var loading))
        {
            return;
        }

        Dot();
        Labelled(FontAwesomeIcon.Hourglass, Palette.Muted, $"Loading scenery: {loading}");
        Kit.Tip("These pieces of scenery are still loading from the game's files. They appear on their own when they're ready.");
    }

    private static void Labelled(FontAwesomeIcon icon, System.Numerics.Vector4 colour, string text)
    {
        Kit.Icon(icon, colour);
        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.TextColored(colour, text);
    }

    private static void Dot()
    {
        ImGui.SameLine();
        Kit.Muted("·");
        ImGui.SameLine();
    }
}
