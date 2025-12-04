using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Diagnostics;
using Phantasmagoria.Safety;

namespace Phantasmagoria.Ui;

internal sealed class TeardownLogSection(TransitionLog transitions, LiveStateController liveState) : IProofSection
{
    public string Title => "Teardown log";

    public void Draw()
    {
        ImGui.Text($"Zone changes seen {liveState.ZoneChangesSeen}");
        ImGui.Text("Newest last. The number is what that trigger found still alive.");
        foreach (var entry in transitions.Entries)
        {
            ImGui.Text($"{entry.At.ToLocalTime():HH:mm:ss.fff}  {entry.LiveObjects,4}  {entry.What}");
        }
    }
}
