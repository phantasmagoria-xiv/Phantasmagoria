using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Interop.Lighting;

namespace Phantasmagoria.Ui;

internal sealed class LightSection(CapabilityRegistry capabilities, LightStage stage, IObjectTable objects) : IProofSection
{
    private const int MaximumBatch = 24;
    private const int AllLights = -1;
    private static readonly Vector3 HeadHeight = new(0f, 1.8f, 0f);
    private static readonly string[] ShapeNames = Enum.GetNames<LightShape>();
    private static readonly string[] AnimationNames = Enum.GetNames<LightAnimationKind>();

    private int shape = (int)LightShape.Point;
    private int animationKind = (int)LightAnimationKind.Flicker;
    private float cyclesPerSecond = 2f;
    private float depth = 0.4f;
    private LightLook look = LightLook.WarmCandle;
    private int editing = AllLights;
    private int count = 1;
    private float spacing = 2f;

    public string Title => "Lights";

    public void Draw()
    {
        using (new DisabledUnless(capabilities.IsUsable(CapabilityId.Light) && objects.LocalPlayer is not null))
        {
            DrawEditTarget();
            DrawLook();
            DrawAnimation();
            DrawSpawnControls();
        }

        ImGui.Text($"Live {stage.LiveCount}, spawned {stage.TotalSpawned}, destroyed {stage.TotalDestroyed}, failed {stage.FailedSpawns}");
    }

    private void DrawEditTarget()
    {
        if (editing >= stage.LiveCount)
        {
            editing = AllLights;
        }

        if (!ImGui.BeginCombo("Editing", DescribeTarget(editing)))
        {
            return;
        }

        for (var target = AllLights; target < stage.LiveCount; target++)
        {
            if (ImGui.Selectable(DescribeTarget(target), target == editing))
            {
                editing = target;
                if (target != AllLights)
                {
                    look = stage.RestLookOf(target);
                }
            }
        }

        ImGui.EndCombo();
    }

    private static string DescribeTarget(int target) =>
        target == AllLights ? "All lights, and new ones" : $"Light {target + 1} only";

    private void DrawLook()
    {
        ImGui.Combo("Shape for new lights", ref shape, ShapeNames, ShapeNames.Length);

        var (color, intensity, range, falloff, cone) = look;
        ImGui.ColorEdit3("Light colour", ref color);
        ImGui.DragFloat("Intensity", ref intensity, 0.1f, 0f, 50f);
        ImGui.DragFloat("Range", ref range, 0.1f, 0.5f, 40f);
        ImGui.DragFloat("Falloff", ref falloff, 0.01f, 0.1f, 10f);
        ImGui.DragFloat("Cone angle", ref cone, 0.5f, 1f, 90f);

        var edited = new LightLook(color, intensity, range, falloff, cone);
        if (edited == look)
        {
            return;
        }

        look = edited;
        if (editing == AllLights)
        {
            stage.Restyle(look);
        }
        else
        {
            stage.Restyle(editing, look);
        }
    }

    private void DrawAnimation()
    {
        ImGui.Combo("Animation (all lights)", ref animationKind, AnimationNames, AnimationNames.Length);
        ImGui.SliderFloat("Cycles per second", ref cyclesPerSecond, 0.05f, 6f);
        ImGui.SliderFloat("Depth", ref depth, 0f, 1f);
        ImGui.Text($"Brightness changes are held to {LightAnimator.MaximumBrightnessCyclesPerSecond:0} per second.");

        stage.Animation = new LightAnimation((LightAnimationKind)animationKind, cyclesPerSecond, depth);
    }

    private void DrawSpawnControls()
    {
        ImGui.SliderInt("Count##light", ref count, 1, MaximumBatch);
        ImGui.SliderFloat("Spacing##light", ref spacing, 0.5f, 6f);

        if (ImGui.Button("Spawn above me##light") && objects.LocalPlayer is { } player)
        {
            var positions = GridFormation.Around(player.Position + HeadHeight, count, spacing).Select(placement => placement.Position);
            stage.Spawn((LightShape)shape, look, positions);
        }

        ImGui.SameLine();
        if (ImGui.Button("Destroy all##light"))
        {
            stage.DestroyAll("destroy button");
        }
    }
}
