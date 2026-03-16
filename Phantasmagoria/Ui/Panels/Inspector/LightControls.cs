using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// The controls of one light's look and animation, used for lights on the stage and for the light about to be placed.
internal static class LightControls
{
    public static readonly string[] ShapeNames = Enum.GetNames<LightShape>();
    private static readonly string[] AnimationNames = Enum.GetNames<LightAnimationKind>();
    private static readonly LightAnimationKind[] AnimationKinds = Enum.GetValues<LightAnimationKind>();

    public static LightShape Shape(LightShape shape)
    {
        var index = (int)shape;
        PropertyGrid.Row("Shape", "Point shines all round, Spot is a cone, Flat is a soft panel.");
        ImGui.Combo("##shape", ref index, ShapeNames, ShapeNames.Length);
        return (LightShape)index;
    }

    public static LightLook Look(LightLook look)
    {
        var (colour, intensity, range, falloff, cone) = look;
        PropertyGrid.Row("Colour");
        ImGui.ColorEdit3("##colour", ref colour);
        PropertyGrid.Row("Intensity");
        ImGui.DragFloat("##intensity", ref intensity, 0.1f, 0f, 50f, "%.1f");
        PropertyGrid.Row("Range");
        ImGui.DragFloat("##range", ref range, 0.1f, 0.5f, 40f, "%.1f");
        PropertyGrid.Row("Falloff", "How fast it fades with distance.");
        ImGui.DragFloat("##falloff", ref falloff, 0.01f, 0.1f, 10f, "%.2f");
        PropertyGrid.Row("Cone angle", "Spot lights, in degrees.");
        ImGui.DragFloat("##cone", ref cone, 0.5f, 1f, 90f, "%.0f°");
        return look with { Color = colour, Intensity = intensity, Range = range, FalloffFactor = falloff, ConeAngleDegrees = cone };
    }

    public static LightAnimation Animation(LightAnimation animation)
    {
        var index = Math.Max(Array.IndexOf(AnimationKinds, animation.Kind), 0);
        var (cyclesPerSecond, depth) = (animation.CyclesPerSecond, animation.Depth);
        PropertyGrid.Row("Animation");
        ImGui.Combo("##animation", ref index, AnimationNames, AnimationNames.Length);
        PropertyGrid.Row("Speed", $"Cycles per second. Changes of brightness are held to {LightAnimator.MaximumBrightnessCyclesPerSecond:0} a second, for the comfort and safety of the audience.");
        ImGui.SliderFloat("##speed", ref cyclesPerSecond, 0.05f, 6f, "%.2f /s");
        PropertyGrid.Row("Depth", "How strongly the animation shows.");
        ImGui.SliderFloat("##depth", ref depth, 0f, 1f, "%.2f");
        return animation with { Kind = AnimationKinds[index], CyclesPerSecond = cyclesPerSecond, Depth = depth };
    }
}
