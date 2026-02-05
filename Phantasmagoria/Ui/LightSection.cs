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
    SceneSelection selection,
    PlacementTool placement,
    IObjectTable objects) : IProofSection
{
    private const int AllLights = -1;
    private static readonly Vector3 HeadHeight = new(0f, 1.8f, 0f);
    private static readonly string[] ShapeNames = Enum.GetNames<LightShape>();
    private static readonly string[] AnimationNames = Enum.GetNames<LightAnimationKind>();

    private int shape = (int)LightShape.Point;
    private LightLook look = LightLook.WarmCandle;
    private LightAnimation animation = new(LightAnimationKind.Flicker, CyclesPerSecond: 2f, Depth: 0.4f);
    private int editing = AllLights;
    private Guid? followedSelection;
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
            FollowTheSceneSelection();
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

    private void FollowTheSceneSelection()
    {
        if (selection.Selected == followedSelection)
        {
            return;
        }

        followedSelection = selection.Selected;
        var index = Editor.Current.Lights.FindIndex(light => light.Id == followedSelection);
        if (index >= 0)
        {
            Show(index);
        }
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
                Edit(target);
            }
        }

        ImGui.EndCombo();
    }

    private void Edit(int target)
    {
        Show(target);
        if (target != AllLights)
        {
            selection.Selected = followedSelection = Editor.Current.Lights[target].Id;
        }
    }

    // Following the scene selection only shows the light's values; it never narrows a selection of several.
    private void Show(int target)
    {
        editing = target;
        if (target == AllLights)
        {
            return;
        }

        var light = Editor.Current.Lights[target];
        (look, animation) = (light.Look, light.Animation);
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
        if (edited != look)
        {
            look = edited;
            ApplyToTarget(light => light with { Look = edited }, "light look");
        }
    }

    private void DrawAnimation()
    {
        var kind = (int)animation.Kind;
        var (_, cyclesPerSecond, depth) = animation;
        ImGui.Combo(editing == AllLights ? "Animation (all lights)" : "Animation (this light)", ref kind, AnimationNames, AnimationNames.Length);
        ImGui.SliderFloat("Cycles per second", ref cyclesPerSecond, 0.05f, 6f);
        ImGui.SliderFloat("Depth", ref depth, 0f, 1f);
        ImGui.Text($"Brightness changes are held to {LightAnimator.MaximumBrightnessCyclesPerSecond:0} per second.");

        var edited = new LightAnimation((LightAnimationKind)kind, cyclesPerSecond, depth);
        if (edited != animation)
        {
            animation = edited;
            ApplyToTarget(light => light with { Animation = edited }, "light animation");
        }
    }

    private void ApplyToTarget(Func<SceneLight, SceneLight> change, string gesture)
    {
        var target = editing;
        Editor.Apply(
            scene => scene with
            {
                Lights = [.. scene.Lights.Select((light, index) => target == AllLights || target == index ? change(light) : light)],
            },
            gesture: $"{gesture} {target}");
    }

    private void AddAround(Vector3 ground)
    {
        var added = GridFormation.Around(ground + HeadHeight, count, spacing)
            .Select(spot => new SceneLight(Guid.NewGuid(), (LightShape)shape, look, spot.Position, animation))
            .ToArray();
        lastAddWasRefused = !Editor.Apply(scene => scene with { Lights = scene.Lights.AddRange(added) });
    }

    private void DrawPlacementControls()
    {
        ImGui.SliderInt("Count##light", ref count, 1, SceneBudget.Lights);
        ImGui.SliderFloat("Spacing##light", ref spacing, 0.5f, 6f);

        if (ImGui.Button("Add above me##light") && objects.LocalPlayer is { } player)
        {
            AddAround(player.Position);
        }

        ImGui.SameLine();
        if (placement.IsArmedBy(this))
        {
            if (ImGui.Button("Stop placing##light"))
            {
                placement.Disarm();
            }
        }
        else if (ImGui.Button("Place by clicking##light"))
        {
            placement.Arm(this, "light", AddAround);
        }

        ImGui.SameLine();
        if (ImGui.Button("Remove all##light"))
        {
            Editor.Apply(scene => scene with { Lights = [] });
        }
    }
}
