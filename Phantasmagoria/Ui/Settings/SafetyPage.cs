using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

internal sealed class SafetyPage(CapabilityRegistry capabilities, LiveStateController liveState, PanicLatch panic, CrashMarker crashMarker, ConsentGate consent) : ISettingsPage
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
                    ? "The game closed last time while a scene was showing, so scenes stay off until you allow them."
                    : "Scenes are off. You're seeing the game as it normally looks.",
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
                PropertyGrid.Row("Scene strength", "How strongly the scene's showing right now. It fades in and out rather than switching all at once.");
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
        Kit.Heading("What venues you join may change for you");
        ConsentChoices.DrawGrants(consent);
        ImGui.Spacing();
        Kit.Heading("Venues open to everyone");
        ConsentChoices.DrawPublicVenues(consent);
        var inTheBar = consent.Book.InServerInfoBar;
        if (ImGui.Checkbox("Name the venue in the server info bar", ref inTheBar))
        {
            consent.ShowInServerInfoBar(inTheBar);
        }

        Kit.Tip("The \"Watching: venue\" entry by the clock. Clicking it opens the Playbill. Hidden, the Playbill still opens to ask before a venue shows you anything, and \"/phantasm playbill\" opens it any time.");
        Kit.MutedWrapped("These choices are saved on this computer. To change what you chose for one venue, use the Playbill while you're there.");

        ImGui.Spacing();
        Kit.Heading("What works in this game version");
        using var table = ImRaii.Table("capabilities", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("Feature", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableSetupColumn("State", ImGuiTableColumnFlags.WidthStretch, 1.4f);
        ImGui.TableSetupColumn("Detail", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableHeadersRow();
        foreach (var status in capabilities.All)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(PlainWords.Of(status.Id));
            ImGui.TableNextColumn();
            ImGui.TextColored(ColourOf(status.State), PlainWords.Of(status.State));
            ImGui.TableNextColumn();
            ImGui.TextWrapped(status.Detail ?? string.Empty);
        }
    }

    private static System.Numerics.Vector4 ColourOf(CapabilityState state) => state switch
    {
        CapabilityState.Available => Palette.Good,
        CapabilityState.AwaitingSelfTest => Palette.Caution,
        CapabilityState.Unresolved => Palette.Muted,
        _ => Palette.Bad,
    };
}
