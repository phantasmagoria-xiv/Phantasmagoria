using System.Numerics;
using ImGuiNET;
using Dalamud.Interface.Windowing;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Safety;

namespace Phantasmagoria.Ui;

internal sealed class ProofWindow : Window
{
    private readonly CapabilityRegistry capabilities;
    private readonly EnvironmentDirector director;
    private readonly LiveStateController liveState;
    private readonly PanicLatch panic;
    private readonly CrashMarker crashMarker;

    private bool overrideFog;
    private bool overrideAmbient;
    private FogLook fog = new(new Vector4(0.6f, 0.1f, 0.1f, 1f), Distance: 30f, Thickness: 1f, Opacity: 0.5f);
    private AmbientLook ambient = new(new Vector3(0.3f, 0.2f, 0.5f), Saturation: 1f);

    public ProofWindow(
        CapabilityRegistry capabilities,
        EnvironmentDirector director,
        LiveStateController liveState,
        PanicLatch panic,
        CrashMarker crashMarker)
        : base("Phantasmagoria — environment proof")
    {
        this.capabilities = capabilities;
        this.director = director;
        this.liveState = liveState;
        this.panic = panic;
        this.crashMarker = crashMarker;

        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(420, 360) };
    }

    public override void Draw()
    {
        DrawSafety();
        ImGui.Separator();
        DrawCapabilities();
        ImGui.Separator();
        DrawEnvironment();

        PublishOverride();
    }

    private void DrawSafety()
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
        ImGui.Text($"Scene weight {liveState.Weight:P0}");
        ImGui.Text(liveState.SuspendReasons == SuspendReasons.None
            ? "Not suspended"
            : $"Suspended: {liveState.SuspendReasons}");
    }

    private void DrawCapabilities()
    {
        foreach (var status in capabilities.All)
        {
            var detail = status.Detail is null ? string.Empty : $" ({status.Detail})";
            ImGui.Text($"{status.Id}: {status.State}{detail}");
        }
    }

    private void DrawEnvironment()
    {
        using var disabled = new DisabledUnless(capabilities.IsUsable(CapabilityId.EnvironmentOverride));

        if (ImGui.Button("Copy the real environment"))
        {
            (fog, ambient) = director.LastReal;
        }

        ImGui.Checkbox("Override fog", ref overrideFog);
        var fogColor = fog.Color;
        var fogDistance = fog.Distance;
        var fogThickness = fog.Thickness;
        var fogOpacity = fog.Opacity;
        ImGui.ColorEdit4("Fog colour", ref fogColor);
        ImGui.DragFloat("Fog distance", ref fogDistance, 0.5f);
        ImGui.DragFloat("Fog thickness", ref fogThickness, 0.05f);
        ImGui.DragFloat("Fog opacity", ref fogOpacity, 0.01f);
        fog = new FogLook(fogColor, fogDistance, fogThickness, fogOpacity);

        ImGui.Checkbox("Override ambient light", ref overrideAmbient);
        var ambientColor = ambient.Color;
        var ambientSaturation = ambient.Saturation;
        ImGui.ColorEdit3("Ambient colour", ref ambientColor);
        ImGui.DragFloat("Ambient saturation", ref ambientSaturation, 0.01f);
        ambient = new AmbientLook(ambientColor, ambientSaturation);
    }

    private void PublishOverride()
    {
        director.Target = new EnvironmentOverride(
            overrideFog ? fog : null,
            overrideAmbient ? ambient : null);
        liveState.OverrideRequested = overrideFog || overrideAmbient;
    }

    private readonly ref struct DisabledUnless
    {
        public DisabledUnless(bool enabled) => ImGui.BeginDisabled(!enabled);

        public void Dispose() => ImGui.EndDisabled();
    }
}
