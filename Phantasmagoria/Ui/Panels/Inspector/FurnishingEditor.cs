using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// What the chosen furnishings share: whether they are solid, their dye, and whether they are drawn as holograms.
internal sealed class FurnishingEditor(Workbench bench, DyePicker dyes)
{
    public void Draw()
    {
        var ids = bench.Selection.All.ToHashSet();
        var hologram = bench.Scene.HologramOf(ids);
        if (!hologram.Any)
        {
            return;
        }

        using var grid = new PropertyGrid("furnishing");
        if (!grid.Shown)
        {
            return;
        }

        if (bench.Scene.SolidityOf(ids) is { } solidity)
        {
            PropertyGrid.Row(
                "Solid",
                "Blocks movement for guests who allow it. Other players may see someone standing on nothing.");
            var solid = solidity == Solidity.All;
            ImGuiP.PushItemFlag(ImGuiItemFlags.MixedValue, solidity == Solidity.Some);
            var clicked = ImGui.Checkbox("##solid", ref solid);
            ImGuiP.PopItemFlag();
            if (clicked)
            {
                bench.Apply(scene => scene.MadeSolid(ids, solid));
            }
        }

        DrawDye(ids);
        DrawHologram(ids, hologram.Shared, hologram.Mixed);
    }

    // For the card of the selection: the dye, where the game lets the item take one.
    public void DrawShort()
    {
        var ids = bench.Selection.All.ToHashSet();
        if (bench.Scene.DyeOf(ids, dyes.CanBeDyed) is null)
        {
            return;
        }

        using var grid = new PropertyGrid("furnishing");
        if (grid.Shown)
        {
            DrawDye(ids);
        }
    }

    private void DrawDye(IReadOnlySet<Guid> ids)
    {
        if (bench.Scene.DyeOf(ids, dyes.CanBeDyed) is var (dye, mixedDyes))
        {
            PropertyGrid.Row("Dye", "Only items the game lets you dye take one.");
            if (dyes.Draw(dye, mixedDyes) is { } picked)
            {
                bench.Apply(scene => scene.Dyed(ids, picked, dyes.CanBeDyed));
            }
        }
    }

    private void DrawHologram(IReadOnlySet<Guid> ids, Hologram? shared, bool mixed)
    {
        PropertyGrid.Row("Hologram", "Faded, like a projection.");
        var on = shared is not null;
        ImGuiP.PushItemFlag(ImGuiItemFlags.MixedValue, mixed);
        var clicked = ImGui.Checkbox("##hologram", ref on);
        ImGuiP.PopItemFlag();
        if (clicked)
        {
            bench.Apply(scene => scene.MadeHolograms(ids, on ? shared ?? new Hologram(Hologram.Usual, Flickers: true) : null));
        }

        if (shared is not { } look)
        {
            return;
        }

        PropertyGrid.Row("Opacity", null);
        var amount = look.Opacity * 100f;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.SliderFloat("##opacity", ref amount, 0f, 100f, "%.0f%%"))
        {
            bench.Apply(scene => scene.MadeHolograms(ids, look with { Opacity = amount / 100f }), gesture: $"opacity {bench.Selection.Changes}");
        }

        PropertyGrid.Row("Flicker", "Shimmers and drops out, in step for every guest.");
        var flickers = look.Flickers;
        if (ImGui.Checkbox("##flicker", ref flickers))
        {
            bench.Apply(scene => scene.MadeHolograms(ids, look with { Flickers = flickers }));
        }
    }
}
