using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Safety;

namespace Phantasmagoria.Ui;

internal sealed class SafetySection(
    CapabilityRegistry capabilities,
    LiveStateController liveState,
    PanicLatch panic,
    CrashMarker crashMarker) : IProofSection
{
    public string Title => "Safety and capabilities";

    public void Draw()
    {
        if (panic.IsEngaged || crashMarker.PreviousSessionEndedWhileLive)
        {
            if (ImGui.Button("Allow scenes again"))
            {
                panic.Release();
                crashMarker.AcknowledgeCrash();
            }
        }
        else if (ImGui.Button("Restore the real world now"))
        {
            panic.Engage();
        }

        ImGui.SameLine();
        ImGui.Text($"Scene weight {liveState.Weight * liveState.YardWeight:P0}");
        ImGui.Text(liveState.SuspendReasons == SuspendReasons.None
            ? "Not suspended"
            : $"Suspended: {liveState.SuspendReasons}");

        foreach (var status in capabilities.All)
        {
            var detail = status.Detail is null ? string.Empty : $" ({status.Detail})";
            ImGui.Text($"{status.Id}: {status.State}{detail}");
        }
    }
}
