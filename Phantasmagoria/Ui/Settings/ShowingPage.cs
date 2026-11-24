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

        Kit.MutedWrapped("Draw less of the scenes you visit. The nearest items are kept. Only affects you.");
        ImGui.Spacing();
        Kit.Heading("How many");
        using (var grid = new PropertyGrid("counts"))
        {
            if (grid.Shown)
            {
                changed = changed with { Furnishings = Count("Furnishings", "##furnishings", changed.Furnishings, SceneBudget.Furnishings, ref finished) };
                changed = changed with { Lights = Count("Lights", "##lights", changed.Lights, SceneBudget.Lights, ref finished, "The costliest to draw. Lower this first.") };
                changed = changed with { Effects = Count("Effects", "##effects", changed.Effects, SceneBudget.Effects, ref finished) };

                PropertyGrid.Row("Light shadows", "Costly to draw. Off: lights still shine.");
                var shadows = changed.Shadows;
                if (ImGui.Checkbox("##shadows", ref shadows))
                {
                    (changed, finished) = (changed with { Shadows = shadows }, true);
                }
            }
        }

        ImGui.Spacing();
        Kit.Heading("How far");
        using (var grid = new PropertyGrid("distance"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Distance limit", "Farther items aren't drawn.");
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
                PropertyGrid.Row("Light brightness", "Dims scene lights, not the game's.");
                var strength = changed.LightStrength * 100f;
                if (ImGui.SliderFloat("##strength", ref strength, ShowingLimits.DimmestLights * 100f, 100f, "%.0f%%"))
                {
                    changed = changed with { LightStrength = strength / 100f };
                }

                finished |= ImGui.IsItemDeactivatedAfterEdit();

                PropertyGrid.Row("Moving furnishings", "Off: moving items stay put.");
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

        Kit.Tip("Off: scenes you can edit are drawn in full.");

        ImGui.Spacing();
        DrawWhatIsSkipped();
        if (Kit.Button("Draw everything", null,changed with { AlsoForMyOwnScenes = false } == ShowingLimits.Everything ? "Nothing's limited." : null))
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
            Kit.MutedWrapped("Nothing skipped.");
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
