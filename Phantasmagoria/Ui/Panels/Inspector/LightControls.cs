using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// The controls of one light's look and animation, used for lights on the stage and for the light about to be placed.
internal static class LightControls
{
    public static readonly string[] ShapeNames = Enum.GetNames<LightShape>();
    private static readonly string[] AnimationNames = Enum.GetNames<LightAnimationKind>();
    private static readonly LightAnimationKind[] AnimationKinds = Enum.GetValues<LightAnimationKind>();

    private static readonly (LightShadows Shadows, string Name, string Tip)[] ShadowChoices =
    [
        (LightShadows.None, "None", "No shadows."),
        (LightShadows.People, "People", "Characters cast shadows."),
        (LightShadows.Everything, "Everything", "Characters, furnishings and the room. Costliest to draw."),
    ];

    public static LightShape Shape(LightShape shape)
    {
        var index = (int)shape;
        PropertyGrid.Row("Shape", "Point: every way. Spot: a cone. Flat: a soft panel.");
        ImGui.Combo("##shape", ref index, ShapeNames, ShapeNames.Length);
        return (LightShape)index;
    }

    public static LightLook Look(LightLook look) => Reach(Brightness(look));

    public static LightLook Brightness(LightLook look)
    {
        var (colour, intensity) = (look.Color, look.Intensity);
        PropertyGrid.Row("Colour");
        ImGui.ColorEdit3("##colour", ref colour);
        PropertyGrid.Row("Intensity");
        ImGui.DragFloat("##intensity", ref intensity, 0.1f, 0f, 50f, "%.1f");
        return look with { Color = colour, Intensity = intensity };
    }

    private static LightLook Reach(LightLook look)
    {
        var (range, falloff, cone) = (look.Range, look.FalloffFactor, look.ConeAngleDegrees);
        PropertyGrid.Row("Range");
        ImGui.DragFloat("##range", ref range, 0.1f, 0.5f, 40f, "%.1f");
        PropertyGrid.Row("Falloff", "How fast it fades with distance.");
        ImGui.DragFloat("##falloff", ref falloff, 0.01f, 0.1f, 10f, "%.2f");
        PropertyGrid.Row("Cone angle", "Spot lights, in degrees.");
        ImGui.DragFloat("##cone", ref cone, 0.5f, 1f, 90f, "%.0f°");
        return look with { Range = range, FalloffFactor = falloff, ConeAngleDegrees = cone };
    }

    // Gives the shadows chosen this frame, or null when nothing was. Casting shadows is offered only while the scene has room.
    public static LightShadows? Shadows(LightShadows shadows, bool mixed, bool roomForMore)
    {
        PropertyGrid.Row(
            "Shadows",
            $"At most {SceneBudget.ShadowedLights} lights per scene. Guests can turn them off.");
        var label = mixed ? "Mixed" : ShadowChoices.First(choice => choice.Shadows == shadows).Name;
        using var combo = ImRaii.Combo("##shadows", label);
        if (!combo)
        {
            return null;
        }

        LightShadows? picked = null;
        foreach (var (choice, name, tip) in ShadowChoices)
        {
            var blocked = choice != LightShadows.None && !roomForMore;
            if (ImGui.Selectable(name, !mixed && choice == shadows, blocked ? ImGuiSelectableFlags.Disabled : ImGuiSelectableFlags.None))
            {
                picked = choice;
            }

            Kit.Tip(blocked ? $"{SceneBudget.ShadowedLights} lights already cast shadows." : tip);
        }

        return picked;
    }

    // Its kind, its speed and its depth: the card of the selection leaves the last out, or the last two.
    public static LightAnimation Animation(LightAnimation animation, bool withSpeed = true, bool withDepth = true)
    {
        var index = Math.Max(Array.IndexOf(AnimationKinds, animation.Kind), 0);
        var (cyclesPerSecond, depth) = (animation.CyclesPerSecond, animation.Depth);
        PropertyGrid.Row("Animation");
        ImGui.Combo("##animation", ref index, AnimationNames, AnimationNames.Length);
        if (withSpeed)
        {
            PropertyGrid.Row("Speed", $"Cycles per second. Brightness changes cap at {LightAnimator.MaximumBrightnessCyclesPerSecond:0}.");
            ImGui.SliderFloat("##speed", ref cyclesPerSecond, 0.05f, 6f, "%.2f /s");
        }

        if (withSpeed && withDepth)
        {
            PropertyGrid.Row("Depth", "How strongly it shows.");
            ImGui.SliderFloat("##depth", ref depth, 0f, 1f, "%.2f");
        }

        return animation with { Kind = AnimationKinds[index], CyclesPerSecond = cyclesPerSecond, Depth = depth };
    }
}
