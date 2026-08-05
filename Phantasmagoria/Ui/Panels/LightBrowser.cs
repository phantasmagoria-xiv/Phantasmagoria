using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Panels.Inspector;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Ready-made lights to start from, the host's own presets, and the light about to be placed.
internal sealed class LightBrowser : IStudioPanel, IPlaceableSource
{
    private const int PresetNameLength = 48;
    private static readonly Vector3 HeadHeight = new(0f, 1.8f, 0f);

    private readonly Workbench bench;
    private readonly LightPresetStore store;
    private readonly Placer placer;

    private LightPreset? chosen = LightPresets.All[0];
    private LightShape shape = LightPresets.All[0].Shape;
    private LightLook look = LightPresets.All[0].Look;
    private LightAnimation animation = new(LightAnimationKind.Flicker, CyclesPerSecond: 2f, Depth: 0.4f);
    private string? chosenSaved;
    private string presetName = string.Empty;

    public LightBrowser(Workbench bench, LightPresetStore store)
    {
        this.bench = bench;
        this.store = store;
        placer = new Placer(bench, this, "lights", SceneBudget.Lights, 0.5f, 6f, 2f, "Add above me", WhyNoRoom, BrushFor);
    }

    public string Title => "Lights";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Lightbulb;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "light";

    public IEnumerable<Placeable> Placeables =>
        LightPresets.All.Select(preset => new Placeable(preset.Name, () => Choose(preset)))
            .Concat(store.Library.Lights.Select(saved => new Placeable(saved.Name, () => Choose(saved))));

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
        DrawSaving();
        placer.Draw("light", whyNot, AddAround, scene => scene with { Lights = [] }, bench.Scene.Lights.Count);
        var none = bench.Scene.Lights.IsEmpty ? "There are no lights in this scene." : null;
        if (Kit.Button("Give every light this look", "Gives every light in the scene this colour, strength and animation. To change only some of them, select them and use the inspector.", whyNot ?? none))
        {
            var (givenLook, givenAnimation) = (look, animation);
            bench.Apply(scene => scene.RelitThroughout(light => light with { Look = givenLook, Animation = givenAnimation }));
        }
    }

    private void DrawPresets()
    {
        Kit.Heading("Starters");
        foreach (var preset in LightPresets.All)
        {
            if (Swatch(preset.Name, preset.Shape, preset.Look, preset == chosen))
            {
                Choose(preset);
            }
        }

        ImGui.Spacing();
        Kit.Heading("Presets");
        if (store.Library.Lights.Count == 0)
        {
            Kit.MutedWrapped("None yet. Set up the next light, then save it here as a preset with a name.");
        }

        foreach (var saved in store.Library.Lights)
        {
            if (Swatch($"{saved.Name}##saved", saved.Shape, saved.Look, IsChosen(saved)))
            {
                Choose(saved);
            }
        }
    }

    private bool IsChosen(SavedLight saved) => string.Equals(saved.Name, chosenSaved, StringComparison.OrdinalIgnoreCase);

    private static bool Swatch(string label, LightShape shape, LightLook look, bool isOn)
    {
        var side = ImGui.GetFrameHeight();
        using var id = ImRaii.PushId(label);
        var corner = ImGui.GetCursorScreenPos();
        var clicked = ImGui.Selectable("##preset", isOn, ImGuiSelectableFlags.None, new Vector2(0f, side));
        var canvas = ImGui.GetWindowDrawList();
        var inset = Kit.Scaled(3f);
        canvas.AddRectFilled(corner + new Vector2(inset), corner + new Vector2(side - inset), Palette.Packed(new Vector4(look.Color, 1f)), Kit.Scaled(3f));
        var textTop = corner.Y + (side - ImGui.GetFontSize()) / 2f;
        canvas.AddText(new Vector2(corner.X + side + ImGui.GetStyle().ItemInnerSpacing.X, textTop), Palette.Packed(Palette.Text), label.Split("##")[0]);
        var kind = shape.ToString();
        canvas.AddText(new Vector2(corner.X + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(kind).X - inset, textTop), Palette.Packed(Palette.Muted), kind);
        return clicked;
    }

    private void Choose(SavedLight saved)
    {
        (chosen, chosenSaved, shape, look, animation, presetName) = (null, saved.Name, saved.Shape, saved.Look, saved.Animation, saved.Name);
        StartPlacing(saved.Name);
    }

    private void DrawSaving()
    {
        Kit.Heading("Save as preset");
        var saveWidth = Kit.ButtonWidth("Save") + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - saveWidth, Kit.Scaled(80f)));
        ImGui.InputTextWithHint("##preset-name", "e.g. Stage wash", ref presetName, PresetNameLength);
        ImGui.SameLine();
        if (Kit.Button("Save", "Saves the next light's shape, colour, strength and animation as a preset. If a preset already has that name, it gets replaced.", presetName.Trim().Length == 0 ? "Give the preset a name." : null))
        {
            store.Library.Save(new SavedLight(presetName, shape, look, animation));
            store.Persist();
            (chosenSaved, chosen) = (presetName.Trim(), null);
            bench.Say($"Saved {presetName.Trim()}.");
        }

        var chosenName = chosenSaved;
        if (Confirm.Button("Delete preset", $"Delete the preset {chosenName} for good? Placed lights keep their look.", "Delete it", whyNot: chosenName is null ? "Choose one of your presets." : null)
            && chosenName is not null)
        {
            store.Library.Remove(chosenName);
            store.Persist();
            chosenSaved = null;
        }
    }

    private void Choose(LightPreset preset)
    {
        (chosen, chosenSaved, shape, look) = (preset, null, preset.Shape, preset.Look);
        StartPlacing(preset.Name);
    }

    private void StartPlacing(string name)
    {
        if (bench.WhyNoEditing(CapabilityId.Light) is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        bench.StartPlacing(BrushFor($"{name} light"));
    }

    private Brush BrushFor(string label) => new(this, label, AddAround, WhyNoRoom) { Settings = DrawTheNewLightSettings, Drafts = Drafted.NameAndLift };

    private void DrawTheNewLight()
    {
        Kit.Heading("The next light");
        DrawTheNewLightSettings();
    }

    private void DrawTheNewLightSettings()
    {
        using var grid = new PropertyGrid("new-light");
        if (!grid.Shown)
        {
            return;
        }

        shape = LightControls.Shape(shape);
        var edited = LightControls.Look(look);
        if (edited != look)
        {
            (look, chosen, chosenSaved) = (edited, null, null);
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
