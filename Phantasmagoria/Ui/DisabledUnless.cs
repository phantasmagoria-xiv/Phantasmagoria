using Dalamud.Bindings.ImGui;

namespace Phantasmagoria.Ui;

internal readonly ref struct DisabledUnless
{
    public DisabledUnless(bool enabled) => ImGui.BeginDisabled(!enabled);

    public void Dispose() => ImGui.EndDisabled();
}
