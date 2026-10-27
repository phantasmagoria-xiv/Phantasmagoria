using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Core.Text;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// The words on a selected sign and how they're drawn. A change is kept once nothing is being typed or dragged, so the
// sign isn't painted again for every letter.
internal sealed class SignEditor(Workbench bench)
{
    private const float LightInFront = 0.8f;

    private (Guid Item, TextSign Sign)? pending;

    public bool Takes(SelectionFacts facts) => facts.IsSingle && Chosen() is { Model.IsText: true };

    public void Draw() => Draw(SignControls.Draw, withALight: true);

    // For the card of the selection.
    public void DrawShort(bool brief) => Draw(sign => SignControls.DrawShort(sign, brief), withALight: false);

    private void Draw(Func<TextSign, TextSign> controls, bool withALight)
    {
        if (Chosen() is not { Model.Text: { } current } item)
        {
            return;
        }

        var shown = pending is { } waiting && waiting.Item == item.Id ? waiting.Sign : current;
        using (var grid = new PropertyGrid("sign"))
        {
            if (grid.Shown)
            {
                var edited = controls(shown);
                if (edited != shown)
                {
                    pending = (item.Id, edited);
                }
            }
        }

        if (pending is { } change && change.Item == item.Id && !ImGui.IsAnyItemActive())
        {
            pending = null;
            if (change.Sign.HasWords && change.Sign != current)
            {
                bench.Apply(scene => scene with { Furnishings = scene.Furnishings.Replace(item, item with { Model = item.Model with { Text = change.Sign } }) });
            }
        }

        if (withALight && Kit.Button("Add a matching light", "Adds a point light in front of the sign, in the letters' colour, so it lights up what's around it.", SceneBudget.WhyNoRoomFor(bench.Scene, lights: 1)))
        {
            AddLight(item, current);
        }
    }

    private void AddLight(SceneFurnishing item, TextSign sign)
    {
        var colour = new Vector3((sign.Colour >> 24) & 0xFF, (sign.Colour >> 16) & 0xFF, (sign.Colour >> 8) & 0xFF) / 255f;
        var middle = item.Placement.Position + new Vector3(0f, item.Placement.Scale.Y * 0.3f, 0f);
        var spot = middle + Vector3.Transform(Vector3.UnitZ * LightInFront, item.Placement.Rotation);
        var light = new SceneLight(Guid.NewGuid(), LightShape.Point, new LightLook(colour, Intensity: 2f, Range: 4f, FalloffFactor: 1f, ConeAngleDegrees: 45f), spot) { Name = "Sign light" };
        if (bench.Apply(scene => scene with { Lights = scene.Lights.Add(light) }))
        {
            bench.Selection.Selected = light.Id;
        }
    }

    private SceneFurnishing? Chosen() =>
        bench.Selection.Selected is { } id ? bench.Scene.Furnishings.Find(furnishing => furnishing.Id == id) : null;
}
