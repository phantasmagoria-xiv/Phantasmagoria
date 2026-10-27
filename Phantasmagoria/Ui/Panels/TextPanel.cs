using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Text;
using Phantasmagoria.Interop.Assets;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Words placed in the world, drawn in the game's own fonts with an outline, shadow, glow or backing, and letters that may
// shine in the dark. The next sign is set up here or in the inspector while it is on the pointer.
internal sealed class TextPanel : IStudioPanel, IPlaceableSource, IDisposable
{
    private const float PreviewHeight = 90f;

    private readonly Workbench bench;
    private readonly SignPanels signs;
    private readonly ITextureProvider textures;
    private readonly Func<string?> whyNoSigns;
    private readonly Placer placer;

    private TextSign sign = SignControls.Starters[0].Sign;
    private (string Drawing, IDalamudTextureWrap Wrap, Vector2 Size)? preview;
    private Task<(string, PaintedSign?)>? painting;

    public TextPanel(Workbench bench, SignPanels signs, ITextureProvider textures, Func<string?> whyNoSigns)
    {
        this.bench = bench;
        this.signs = signs;
        this.textures = textures;
        this.whyNoSigns = whyNoSigns;
        placer = new Placer(bench, this, "signs", 1, 0.5f, 6f, 2f, whyNoRoom: WhyNoRoom, brushFor: BrushFor);
    }

    public string Title => "Text";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Font;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "sign";

    public IEnumerable<Placeable> Placeables => SignControls.Starters.Select(starter => new Placeable($"{starter.Name} sign", () => Choose(starter.Sign)));

    public void Draw()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Palette.Muted, "Start from");
        foreach (var (name, starter) in SignControls.Starters)
        {
            Kit.NextInRow(Kit.ButtonWidth(name));

            if (Kit.Button(name, "Picks it up to place."))
            {
                Choose(starter);
            }
        }

        if (WhyNot() is { } whyNot)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, whyNot, Theme.Palette.Caution);
        }

        DrawPreview();
        Kit.Heading("The next sign");
        DrawSettings();
        placer.Draw(sign.HasWords ? Label : null, WhyNot() ?? (sign.HasWords ? null : "Write some words first."), AddAround, scene => scene with { Furnishings = scene.Furnishings.RemoveAll(item => item.Model.IsText) }, bench.Scene.Furnishings.Count(item => item.Model.IsText));
    }

    public void Dispose() => preview?.Wrap.Dispose();

    private string Label => $"Text “{Kit.Fitted(sign.Words.Split('\n')[0], Kit.Scaled(140f))}”";

    private void DrawSettings()
    {
        using var grid = new PropertyGrid("next-sign");
        if (grid.Shown)
        {
            sign = SignControls.Draw(sign);
        }
    }

    // A picture of the next sign, painted again once nothing is being dragged or typed.
    private void DrawPreview()
    {
        if (painting is { IsCompleted: true } done)
        {
            painting = null;
            if (done.Result is (var drawing, { } painted))
            {
                preview?.Wrap.Dispose();
                preview = (drawing, textures.CreateFromRaw(RawImageSpecification.Rgba32(painted.Width, painted.Height), painted.Rgba, "Phantasmagoria sign preview"), new Vector2(painted.Width, painted.Height));
            }
        }

        if (painting is null && sign.HasWords && preview?.Drawing != sign.Drawing && !ImGui.IsAnyItemActive())
        {
            var (wanted, drawing) = (sign, sign.Drawing);
            painting = Task.Run(() => (drawing, signs.Preview(wanted)));
        }

        if (preview is not { } shown)
        {
            ImGui.Dummy(new Vector2(0f, Kit.Scaled(PreviewHeight)));
            return;
        }

        var height = Kit.Scaled(PreviewHeight);
        var size = new Vector2(shown.Size.X / shown.Size.Y * height, height);
        if (size.X > ImGui.GetContentRegionAvail().X)
        {
            size *= ImGui.GetContentRegionAvail().X / size.X;
        }

        var corner = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddRectFilled(corner, corner + size, ImGui.GetColorU32(new Vector4(0.12f, 0.14f, 0.13f, 1f)), Kit.Scaled(4f));
        ImGui.Image(shown.Wrap.Handle, size);
        Kit.Tip("Preview. In the world, scene light applies unless it shines.");
    }

    private string? WhyNot() => bench.WhyNoEditing(CapabilityId.Furnishing) ?? whyNoSigns();

    private void Choose(TextSign starter)
    {
        sign = starter;
        if (WhyNot() is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        bench.StartPlacing(BrushFor(Label));
    }

    private Brush BrushFor(string label) => new(this, label, AddAround, WhyNoRoom) { Settings = DrawSettings, SettingsTitle = "Text", CanBeSolid = false };

    private static string? WhyNoRoom(Scene scene) => SceneBudget.WhyNoRoomFor(scene, furnishings: 1);

    private void AddAround(Vector3 ground, float headingDegrees)
    {
        if (!sign.HasWords)
        {
            bench.Say("Write some words first.", isBad: true);
            return;
        }

        var standing = new Placement(ground, new Orientation(headingDegrees, 0f, 0f).ToQuaternion(), Vector3.One);
        var placed = new SceneFurnishing(Guid.NewGuid(), FurnishingModel.Sign(sign), standing);
        if (bench.Apply(scene => scene with { Furnishings = scene.Furnishings.Add(placed) }))
        {
            bench.Selection.Selected = placed.Id;
        }
        else
        {
            bench.Say(SceneBudget.NoRoomForFurnishings, isBad: true);
        }
    }
}
