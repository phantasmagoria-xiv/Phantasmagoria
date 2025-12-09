using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Lighting;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Ui;

internal sealed class LightSection(
    CapabilityRegistry capabilities,
    LightStage stage,
    SceneRealiser realiser,
    IObjectTable objects) : IProofSection
{
    private const int AllLights = -1;
    private static readonly Vector3 HeadHeight = new(0f, 1.8f, 0f);
    private static readonly string[] ShapeNames = Enum.GetNames<LightShape>();
    private static readonly string[] AnimationNames = Enum.GetNames<LightAnimationKind>();

    private int shape = (int)LightShape.Point;
    private LightAnimation animation = new(LightAnimationKind.Flicker, CyclesPerSecond: 2f, Depth: 0.4f);
    private LightAnimation publishedAnimation = LightAnimation.Steady;
    private LightLook look = LightLook.WarmCandle;
    private int editing = AllLights;
    private int count = 1;
    private float spacing = 2f;
    private bool lastAddWasRefused;

    public string Title => "Lights";

    private SceneEditor Editor => realiser.Editor;

    public void Draw()
    {
        var canEdit = capabilities.IsUsable(CapabilityId.Light) && realiser.Stage is not null && objects.LocalPlayer is not null;
        using (new DisabledUnless(canEdit))
        {
            DrawEditTarget();
            DrawLook();
            DrawAnimation();
            DrawPlacementControls();
        }

        if (lastAddWasRefused)
        {
            ImGui.Text($"Not added: a stage holds at most {SceneBudget.Lights} lights.");
        }

        ImGui.Text($"In scene {Editor.Current.Lights.Count}, live {stage.LiveCount}, spawned {stage.TotalSpawned}, destroyed {stage.TotalDestroyed}, failed {stage.FailedSpawns}");
    }

    private void DrawEditTarget()
    {
        var lights = Editor.Current.Lights;
        if (editing >= lights.Count)
        {
            editing = AllLights;
        }

        if (!ImGui.BeginCombo("Editing", DescribeTarget(editing)))
        {
            return;
        }

        for (var target = AllLights; target < lights.Count; target++)
        {
            if (ImGui.Selectable(DescribeTarget(target), target == editing))
            {
                editing = target;
                if (target != AllLights)
                {
                    look = lights[target].Look;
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
        var target = editing;
        Editor.Apply(
            scene => scene with
            {
                Lights = [.. scene.Lights.Select((light, index) => target == AllLights || target == index ? light with { Look = edited } : light)],
            },
            gesture: $"light look {target}");
    }

    private void DrawAnimation()
    {
        if (Editor.Current.LightAnimation != publishedAnimation)
        {
            animation = publishedAnimation = Editor.Current.LightAnimation;
        }

        var kind = (int)animation.Kind;
        var (_, cyclesPerSecond, depth) = animation;
        ImGui.Combo("Animation (all lights)", ref kind, AnimationNames, AnimationNames.Length);
        ImGui.SliderFloat("Cycles per second", ref cyclesPerSecond, 0.05f, 6f);
        ImGui.SliderFloat("Depth", ref depth, 0f, 1f);
        ImGui.Text($"Brightness changes are held to {LightAnimator.MaximumBrightnessCyclesPerSecond:0} per second.");

        animation = new LightAnimation((LightAnimationKind)kind, cyclesPerSecond, depth);
        if (animation != publishedAnimation && realiser.Stage is not null)
        {
            publishedAnimation = animation;
            Editor.Apply(scene => scene with { LightAnimation = animation }, gesture: "light animation");
        }
    }

    private void DrawPlacementControls()
    {
        ImGui.SliderInt("Count##light", ref count, 1, SceneBudget.Lights);
        ImGui.SliderFloat("Spacing##light", ref spacing, 0.5f, 6f);

        if (ImGui.Button("Add above me##light") && objects.LocalPlayer is { } player)
        {
            var added = GridFormation.Around(player.Position + HeadHeight, count, spacing)
                .Select(placement => new SceneLight(Guid.NewGuid(), (LightShape)shape, look, placement.Position));
            lastAddWasRefused = !Editor.Apply(scene => scene with { Lights = scene.Lights.AddRange(added) });
        }

        ImGui.SameLine();
        if (ImGui.Button("Remove all##light"))
        {
            Editor.Apply(scene => scene with { Lights = [] });
        }
    }
}
