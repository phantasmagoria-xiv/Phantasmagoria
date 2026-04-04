using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// Where the stage stands with Lantern: the live pill, publishing, editing live, and the menu that explains them.
internal sealed class SharingControls(Workbench bench, TableauSharing sharing, LanternLink link, Action openSettings)
{
    private const string Menu = "sharing";
    private bool menuIsWanted;

    public bool EditsLive => link.Settings.EditLive;

    public string PillText => SharingPhrases.LivePill(sharing.Stage is not null, sharing.IsLive, sharing.Stage is { MayPublish: true }, sharing.Audience);

    public string ShortPillText => sharing.Stage is null ? "Local" : sharing.IsLive ? "Live" : "Offline";

    public string? WhyNotShared => sharing.Stage switch
    {
        null => "This stage is not a venue of one of your groups. Register it in Settings, on the Lantern tab.",
        { MayPublish: false } => "Only the hosts of this venue can publish here.",
        _ => null,
    };

    public string? WhyNotPublish =>
        WhyNotShared
        ?? (sharing.IsBusy ? "Asking Lantern…" : null)
        ?? (PublishLabel is null ? sharing.Standing == Standing.InStep ? "Everything here is already published." : "There is nothing here to publish yet." : null);

    private string? PublishLabel => sharing.Stage is { } stage ? SharingPhrases.PublishLabel(stage, sharing.Standing, bench.Scene.IsEmpty) : null;

    public void OpenMenu() => menuIsWanted = true;

    public void EditLive(bool on) => link.EditLive(on);

    public void DrawPill(bool brief)
    {
        var (ink, fill) = sharing.Stage is null
            ? (Palette.Muted, Palette.Lifted)
            : sharing.IsLive ? (Palette.Good, Palette.Faded(Palette.Good, 0.18f)) : (Palette.Caution, Palette.Faded(Palette.Caution, 0.18f));
        var tip = sharing.Stage is { } shared
            ? $"{SharingPhrases.LiveLine(sharing.IsLive, shared.MayPublish, sharing.Audience)}\n{SharingPhrases.InBrief(sharing.Standing, sharing.IsEditingLive, sharing.LatestOnLantern)}\nClick for more."
            : "This stage is not a venue of one of your groups, so only you see it. Click for more.";
        if (Kit.Pill($"{(brief ? ShortPillText : PillText)}###live-pill", ink, fill, tip))
        {
            OpenMenu();
        }
    }

    public void DrawLiveToggle()
    {
        var mayPublish = sharing.Stage is { MayPublish: true };
        var tip = EditsLive
            ? "Edit live is on: everyone present sees each change as you make it. Click to work privately until you publish."
            : "Edit live is off: your changes stay private until you publish. Click to show each change to everyone present as you make it.";
        if (Kit.IconButton(FontAwesomeIcon.BroadcastTower, tip, mayPublish ? null : WhyNotShared, lit: mayPublish && EditsLive, colour: sharing.IsEditingLive ? Palette.Good : null))
        {
            EditLive(!EditsLive);
        }
    }

    public void DrawPublish(bool withLabel)
    {
        var whyNot = WhyNotPublish;
        if (Kit.IconTextOrIconButton(withLabel, FontAwesomeIcon.CloudUploadAlt, "Publish", PublishLabel ?? "Send this stage to everyone in the venue.", whyNot, colour: whyNot is null ? Palette.Accent : null))
        {
            Publish();
        }
    }

    // Publishing over someone else's newer revision is asked about first, in the menu.
    public void Publish()
    {
        if (sharing.Standing == Standing.NewerOnLantern)
        {
            OpenMenu();
        }
        else if (WhyNotPublish is null)
        {
            sharing.Publish();
        }
    }

    public void DrawMenu()
    {
        if (menuIsWanted)
        {
            menuIsWanted = false;
            ImGui.OpenPopup(Menu);
        }

        using var menu = ImRaii.Popup(Menu);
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
                ImGui.TextUnformatted("This stage is not a venue of one of your groups, so only you see what you build here.");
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
            DrawActions(stage);
        }
        finally
        {
            ImGui.PopTextWrapPos();
        }
    }

    private void DrawActions(SharedStage stage)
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
