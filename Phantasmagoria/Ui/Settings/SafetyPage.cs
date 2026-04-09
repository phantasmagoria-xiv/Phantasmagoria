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
        Kit.Heading("The real world");
        if (panic.IsEngaged || crashMarker.PreviousSessionEndedWhileLive)
        {
            Kit.Notice(
                FontAwesomeIcon.PowerOff,
                crashMarker.PreviousSessionEndedWhileLive && !panic.IsEngaged
                    ? "The game ended last time while a scene was showing, so scenes are held back until you allow them."
                    : "Scenes are held back: you see the game as it really is.",
                Palette.Caution);
            if (Kit.IconTextButton(FontAwesomeIcon.Play, "Allow scenes again", "Also: /phantasm on", colour: Palette.Base, fill: Palette.Good))
            {
                panic.Release();
                crashMarker.AcknowledgeCrash();
            }
        }
        else if (Kit.IconTextButton(FontAwesomeIcon.PowerOff, "Restore the real world now", "Removes everything Phantasmagoria shows you, at once. Also: /phantasm off", colour: Palette.Base, fill: Palette.Bad))
        {
            panic.Engage();
        }

        ImGui.Spacing();
        using (var grid = new PropertyGrid("standing"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Scene weight", "How strongly the scene shows right now: it fades in and out rather than snapping.");
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted($"{liveState.Weight * liveState.YardWeight:P0}");
                PropertyGrid.Row("Suspended", "Scenes are never shown in combat, duties, cutscenes, PvP, group pose or while arranging housing.");
                ImGui.AlignTextToFramePadding();
                if (liveState.SuspendReasons == SuspendReasons.None)
                {
                    ImGui.TextColored(Palette.Good, "No");
                }
                else
                {
                    ImGui.TextColored(Palette.Caution, liveState.SuspendReasons.ToString());
                }
            }
        }

        ImGui.Spacing();
        Kit.Heading("What a venue you have joined may change for you");
        ConsentChoices.DrawGrants(consent);
        ImGui.Spacing();
        Kit.Heading("Venues open to everyone");
        ConsentChoices.DrawPublicVenues(consent);
        Kit.MutedWrapped("These choices are kept on this computer. What you chose at one venue is changed on its playbill.");

        ImGui.Spacing();
        Kit.Heading("What works in this game version");
        using var table = ImRaii.Table("capabilities", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("Capability", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableSetupColumn("State", ImGuiTableColumnFlags.WidthStretch, 1.4f);
        ImGui.TableSetupColumn("Detail", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableHeadersRow();
        foreach (var status in capabilities.All)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(status.Id.ToString());
            ImGui.TableNextColumn();
            ImGui.TextColored(ColourOf(status.State), status.State.ToString());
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
