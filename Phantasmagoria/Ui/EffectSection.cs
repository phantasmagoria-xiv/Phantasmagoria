using ImGuiNET;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Interop.Effects;

namespace Phantasmagoria.Ui;

internal sealed class EffectSection(CapabilityRegistry capabilities, EffectStage stage, IClientState clientState) : IProofSection
{
    private const int MaximumBatch = 48;

    private string path = string.Empty;
    private int count = 1;
    private float spacing = 1.5f;

    public string Title => "Effects";

    public void Draw()
    {
        using (new DisabledUnless(capabilities.IsUsable(CapabilityId.Effect) && clientState.LocalPlayer is not null))
        {
            ImGui.InputTextWithHint("Effect path", "a game path ending in .avfx", ref path, 256);
            var pathExists = stage.Exists(path);
            ImGui.Text(pathExists ? "Found in the game files." : "Not found in the game files.");

            ImGui.SliderInt("Count##effect", ref count, 1, MaximumBatch);
            ImGui.SliderFloat("Spacing##effect", ref spacing, 0.5f, 6f);

            using (new DisabledUnless(pathExists))
            {
                if (ImGui.Button("Spawn at my feet##effect") && clientState.LocalPlayer is { } player)
                {
                    stage.Spawn(path, GridFormation.Around(player.Position, count, spacing).Select(placement => placement.Position));
                }
            }

            ImGui.SameLine();
            if (ImGui.Button("Destroy all##effect"))
            {
                stage.DestroyAll("destroy button");
            }
        }

        ImGui.Text($"Live {stage.LiveCount}, spawned {stage.TotalSpawned}, destroyed {stage.TotalDestroyed}, loop refreshes {stage.LoopRefreshes}");
    }
}
