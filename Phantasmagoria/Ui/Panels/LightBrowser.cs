using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Panels.Inspector;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Ready-made lights to start from, and the light about to be placed.
internal sealed class LightBrowser : IStudioPanel, IPlaceableSource
{
    private static readonly Vector3 HeadHeight = new(0f, 1.8f, 0f);

    private readonly Workbench bench;
    private readonly Placer placer;

    private LightPreset? chosen = LightPresets.All[0];
    private LightShape shape = LightPresets.All[0].Shape;
    private LightLook look = LightPresets.All[0].Look;
    private LightAnimation animation = new(LightAnimationKind.Flicker, CyclesPerSecond: 2f, Depth: 0.4f);

    public LightBrowser(Workbench bench)
    {
        this.bench = bench;
        placer = new Placer(bench, this, "lights", SceneBudget.Lights, 0.5f, 6f, 2f, "Add above me", WhyNoRoom);
    }

    public string Title => "Lights";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Lightbulb;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "light";

    public IEnumerable<Placeable> Placeables => LightPresets.All.Select(preset => new Placeable(preset.Name, () => Choose(preset)));

    public void Draw()
    {
        var whyNot = bench.WhyNoEditing(CapabilityId.Light);
        if (whyNot is not null)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, whyNot, Palette.Caution);
        }

        var wide = Columns.IsWide;
        using (var list = ImRaii.Child("presets", Columns.ListSize(wide), true))
        {
            if (list)
            {
                DrawPresets();
            }
        }

        if (wide)
        {
            ImGui.SameLine();
        }

        using var options = ImRaii.Group();
        DrawTheNewLight();
        placer.Draw("light", whyNot, AddAround, scene => scene with { Lights = [] }, bench.Scene.Lights.Count);
        var none = bench.Scene.Lights.IsEmpty ? "No lights in the scene." : null;
        if (Kit.Button("Give every light this look", "Colour, strength and animation.", whyNot ?? none))
        {
            var (givenLook, givenAnimation) = (look, animation);
            bench.Apply(scene => scene.RelitThroughout(light => light with { Look = givenLook, Animation = givenAnimation }));
        }
    }

    private void DrawPresets()
    {
        var side = ImGui.GetFrameHeight();
        foreach (var preset in LightPresets.All)
        {
            using var id = ImRaii.PushId(preset.Name);
            var corner = ImGui.GetCursorScreenPos();
            if (ImGui.Selectable("##preset", preset == chosen, ImGuiSelectableFlags.None, new Vector2(0f, side)))
            {
                Choose(preset);
            }

            var canvas = ImGui.GetWindowDrawList();
            var inset = Kit.Scaled(3f);
            canvas.AddRectFilled(corner + new Vector2(inset), corner + new Vector2(side - inset), Palette.Packed(new Vector4(preset.Look.Color, 1f)), Kit.Scaled(3f));
            var textTop = corner.Y + (side - ImGui.GetFontSize()) / 2f;
            canvas.AddText(new Vector2(corner.X + side + ImGui.GetStyle().ItemInnerSpacing.X, textTop), Palette.Packed(Palette.Text), preset.Name);
            var kind = preset.Shape.ToString();
            canvas.AddText(new Vector2(corner.X + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(kind).X - inset, textTop), Palette.Packed(Palette.Muted), kind);
        }
    }

    private void Choose(LightPreset preset)
    {
        (chosen, shape, look) = (preset, preset.Shape, preset.Look);
        if (bench.WhyNoEditing(CapabilityId.Light) is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        bench.StartPlacing(new Brush(this, $"{preset.Name} light", AddAround, WhyNoRoom));
    }

    private void DrawTheNewLight()
    {
        Kit.Heading("The next light");
        using var grid = new PropertyGrid("new-light");
        if (!grid.Shown)
        {
            return;
        }

        shape = LightControls.Shape(shape);
        var edited = LightControls.Look(look);
        if (edited != look)
        {
            (look, chosen) = (edited, null);
        }

        animation = LightControls.Animation(animation);
    }

    private static string? WhyNoRoom(Scene scene) => SceneBudget.WhyNoRoomFor(scene, lights: 1);

    private void AddAround(Vector3 ground, float headingDegrees)
    {
        Quaternion? aim = headingDegrees == 0f ? null : new Orientation(headingDegrees, 0f, 0f).ToQuaternion();
        var added = GridFormation.Around(ground + HeadHeight, placer.Count, placer.Spacing)
            .Select(spot => new SceneLight(Guid.NewGuid(), shape, look, spot.Position, animation, aim))
            .ToArray();
        if (bench.Apply(scene => scene with { Lights = scene.Lights.AddRange(added) }))
        {
            bench.Selection.Selected = added[^1].Id;
        }
        else
        {
            bench.Say($"Not added: a scene holds at most {SceneBudget.Lights} lights.", isBad: true);
        }
    }
}
