using System.Numerics;
using ImGuiNET;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Safety;

namespace Phantasmagoria.Ui;

internal sealed class EnvironmentSection(
    CapabilityRegistry capabilities,
    EnvironmentDirector director,
    LiveStateController liveState) : IProofSection
{
    private bool overrideFog;
    private bool overrideAmbient;
    private FogLook fog = new(new Vector4(0.6f, 0.1f, 0.1f, 1f), Distance: 30f, Thickness: 1f, Opacity: 0.5f);
    private AmbientLook ambient = new(new Vector3(0.3f, 0.2f, 0.5f), Saturation: 1f);

    public string Title => "Environment";

    public void Draw()
    {
        using (new DisabledUnless(capabilities.IsUsable(CapabilityId.EnvironmentOverride)))
        {
            if (ImGui.Button("Copy the real environment"))
            {
                var real = director.LastReal;
                fog = real.Fog;
                ambient = real.Ambient;
            }

            DrawFog();
            DrawAmbient();
        }

        director.Target = new EnvironmentOverride(overrideFog ? fog : null, overrideAmbient ? ambient : null);
        liveState.OverrideRequested = overrideFog || overrideAmbient;
    }

    private void DrawFog()
    {
        ImGui.Checkbox("Override fog", ref overrideFog);
        var (color, distance, thickness, opacity) = fog;
        ImGui.ColorEdit4("Fog colour", ref color);
        ImGui.DragFloat("Fog distance", ref distance, 0.5f);
        ImGui.DragFloat("Fog thickness", ref thickness, 0.05f);
        ImGui.DragFloat("Fog opacity", ref opacity, 0.01f);
        fog = new FogLook(color, distance, thickness, opacity);
    }

    private void DrawAmbient()
    {
        ImGui.Checkbox("Override ambient light", ref overrideAmbient);
        var (color, saturation) = ambient;
        ImGui.ColorEdit3("Ambient colour", ref color);
        ImGui.DragFloat("Ambient saturation", ref saturation, 0.01f);
        ambient = new AmbientLook(color, saturation);
    }
}
