using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

internal sealed class SafetyPage(LiveStateController liveState, PanicLatch panic, CrashMarker crashMarker, ConsentGate consent) : ISettingsPage
{
    public string Title => "Safety";

    public void Draw()
    {
        Kit.Heading("Turn everything off");
        if (panic.IsEngaged || crashMarker.PreviousSessionEndedWhileLive)
        {
            Kit.Notice(
                FontAwesomeIcon.PowerOff,
                crashMarker.PreviousSessionEndedWhileLive && !panic.IsEngaged
                    ? "The game closed mid-scene last time. Scenes stay off until allowed."
                    : "Scenes are off.",
                Palette.Caution);
            if (Kit.IconTextButton(FontAwesomeIcon.Play, "Allow scenes again", "Also: /phantasm on", colour: Palette.Base, fill: Palette.Good))
            {
                panic.Release();
                crashMarker.AcknowledgeCrash();
            }
        }
        else if (Kit.IconTextButton(FontAwesomeIcon.PowerOff, "Hide everything now", "Also: /phantasm off", colour: Palette.Base, fill: Palette.Bad))
        {
            panic.Engage();
        }

        ImGui.Spacing();
        using (var grid = new PropertyGrid("standing"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Scene strength", "Scenes fade in and out rather than switch.");
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted($"{liveState.Weight * liveState.YardWeight:P0}");
                PropertyGrid.Row("Paused", "Off in combat, duties, cutscenes, PvP, group pose and while arranging housing.");
                ImGui.AlignTextToFramePadding();
                if (liveState.SuspendReasons == SuspendReasons.None)
                {
                    ImGui.TextColored(Palette.Good, "No");
                }
                else
                {
                    ImGui.TextColored(Palette.Caution, PlainWords.Of(liveState.SuspendReasons));
                }
            }
        }

        ImGui.Spacing();
        Kit.Heading("What stages you join may change for you");
        ConsentChoices.DrawGrants(consent);
        ImGui.Spacing();
        Kit.Heading("Stages open to everyone");
        ConsentChoices.DrawPublicVenues(consent);
        var inTheBar = consent.Book.InServerInfoBar;
        if (ImGui.Checkbox("Name the stage in the server info bar", ref inTheBar))
        {
            consent.ShowInServerInfoBar(inTheBar);
        }

        Kit.Tip("Shows \"Watching: stage\" by the clock. Click it for the Playbill.");
        Kit.MutedWrapped("Saved on this computer. For one stage, use the Playbill there.");

        ImGui.Spacing();
        Kit.Heading("Open world");
        var asks = consent.Book.PublicSites != Joining.Never;
        if (ImGui.Checkbox("Ask me about public Projection Anchors", ref asks))
        {
            consent.AtPublicSites(asks ? Joining.Ask : Joining.Never);
        }

        Kit.Tip("Off: public stages never ask or show. Your groups' stages still do.");
        ImGui.Spacing();
        Kit.Heading("Projection Anchors");
        var markers = consent.Book.ShowsAnchorMarkers;
        if (ImGui.Checkbox("Show Projection Anchor markers", ref markers))
        {
            consent.ShowAnchorMarkers(markers);
        }

        Kit.Tip("A silent lost soul over each nearby anchor. Needs Penumbra.");
        var outlines = consent.Book.ShowsAnchorOutlines;
        if (ImGui.Checkbox("Show Projection Anchor outlines", ref outlines))
        {
            consent.ShowAnchorOutlines(outlines);
        }

        Kit.Tip("Draws the edge of your anchor while the Studio is open.");
    }
}
