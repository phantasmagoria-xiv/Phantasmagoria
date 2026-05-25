using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

// How much of other people's scenes this computer draws, for players whose game slows down or who find movement uncomfortable.
internal sealed class ShowingPage(ShowingLimiter limiter, ShowingLimitsStore store) : ISettingsPage
{
    private const float DefaultDistance = 60f;

    public string Title => "Performance";

    public void Draw()
    {
        var limits = limiter.Limits;
        var changed = limits;
        var finished = false;

        Kit.MutedWrapped("Draw less of the scenes you visit. When a scene has more than you allow, the items nearest to you are drawn and the rest are skipped. Hosts are not told. Nothing here changes what anyone else sees.");
        ImGui.Spacing();
        Kit.Heading("How many");
        using (var grid = new PropertyGrid("counts"))
        {
            if (grid.Shown)
            {
                changed = changed with { Furnishings = Count("Furnishings", "##furnishings", changed.Furnishings, SceneBudget.Furnishings, ref finished) };
                changed = changed with { Lights = Count("Lights", "##lights", changed.Lights, SceneBudget.Lights, ref finished, "Lights cost the most to draw. Lowering this helps most on a slow computer.") };
                changed = changed with { Effects = Count("Effects", "##effects", changed.Effects, SceneBudget.Effects, ref finished) };
            }
        }

        ImGui.Spacing();
        Kit.Heading("How far");
        using (var grid = new PropertyGrid("distance"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Distance limit", "Items farther from you than this are not drawn.");
                var limited = changed.Distance is not null;
                if (ImGui.Checkbox("##limited", ref limited))
                {
                    (changed, finished) = (changed with { Distance = limited ? DefaultDistance : null }, true);
                }

                if (changed.Distance is { } distance)
                {
                    PropertyGrid.Row("Draw within");
                    if (ImGui.SliderFloat("##within", ref distance, ShowingLimits.NearestDistance, ShowingLimits.FarthestDistance, "%.0f yalms"))
                    {
                        changed = changed with { Distance = distance };
                    }

                    finished |= ImGui.IsItemDeactivatedAfterEdit();
                }
            }
        }

        ImGui.Spacing();
        Kit.Heading("Comfort");
        using (var grid = new PropertyGrid("comfort"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Light brightness", "Dims every light a scene adds. The game's own lights are not changed.");
                var strength = changed.LightStrength * 100f;
                if (ImGui.SliderFloat("##strength", ref strength, ShowingLimits.DimmestLights * 100f, 100f, "%.0f%%"))
                {
                    changed = changed with { LightStrength = strength / 100f };
                }

                finished |= ImGui.IsItemDeactivatedAfterEdit();

                PropertyGrid.Row("Moving furnishings", "When off, furnishings, lights and effects that a host set moving stay where they were placed.");
                var movement = changed.Movement;
                if (ImGui.Checkbox("##movement", ref movement))
                {
                    (changed, finished) = (changed with { Movement = movement }, true);
                }

                PropertyGrid.Row("Animated lights", "Off: lights hold steady. Cues still change them.");
                var animation = changed.LightAnimation;
                if (ImGui.Checkbox("##animation", ref animation))
                {
                    (changed, finished) = (changed with { LightAnimation = animation }, true);
                }
            }
        }

        ImGui.Spacing();
        var own = changed.AlsoForMyOwnScenes;
        if (ImGui.Checkbox("Use these limits in scenes I can edit too", ref own))
        {
            (changed, finished) = (changed with { AlsoForMyOwnScenes = own }, true);
        }

        Kit.Tip("Off: scenes you can edit are always drawn in full, so what you build is what you see.");

        ImGui.Spacing();
        DrawWhatIsSkipped();
        if (Kit.Button("Draw everything", "Put every limit back to the most a scene can hold.", changed with { AlsoForMyOwnScenes = false } == ShowingLimits.Everything ? "Nothing is limited." : null))
        {
            (changed, finished) = (ShowingLimits.Everything with { AlsoForMyOwnScenes = changed.AlsoForMyOwnScenes }, true);
        }

        if (changed != limits)
        {
            limiter.Limits = changed;
        }

        if (finished)
        {
            store.Save(limiter.Limits);
        }
    }

    private static int Count(string name, string id, int value, int most, ref bool finished, string? tip = null)
    {
        PropertyGrid.Row(name, tip);
        ImGui.SliderInt(id, ref value, 0, most, value >= most ? "All (%d)" : "%d");
        finished |= ImGui.IsItemDeactivatedAfterEdit();
        return value;
    }

    private void DrawWhatIsSkipped()
    {
        var skipped = limiter.Skipped;
        if (skipped.IsNone)
        {
            Kit.MutedWrapped("Nothing is being skipped right now.");
            return;
        }

        var parts = new[] { Counted.Of(skipped.Furnishings, "furnishing"), Counted.Of(skipped.Lights, "light"), Counted.Of(skipped.Effects, "effect") }
            .Where(part => part is not null);
        Kit.Notice(FontAwesomeIcon.EyeSlash, $"Not drawn:{string.Join(", ", parts)}.", Palette.Caution);
    }

    private static class Counted
    {
        public static string? Of(int count, string noun) => count switch
        {
            0 => null,
            1 => $"1 {noun}",
            _ => $"{count} {noun}s",
        };
    }
}
