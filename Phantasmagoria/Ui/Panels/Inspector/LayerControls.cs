using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Environment.Borrowed;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// The raw values inside each layer of the environment, folded away until a host wants them.
internal sealed class LayerControls(SkyCatalogue skies)
{
    public void Draw(LookLayer layer, EnvironmentDesk desk, IReadOnlyList<WeatherEffectSlot> effectChoices)
    {
        using var grid = new PropertyGrid($"layer{(int)layer}");
        if (!grid.Shown)
        {
            return;
        }

        switch (layer)
        {
            case LookLayer.Sky:
                DrawSky(desk);
                break;
            case LookLayer.Light:
                DrawLight(desk);
                break;
            case LookLayer.Fog:
                DrawFog(desk);
                break;
            case LookLayer.Clouds:
                DrawClouds(desk);
                break;
            case LookLayer.Rain:
                DrawRain(desk);
                break;
            case LookLayer.SnowAndDust:
                DrawParticles(desk);
                break;
            case LookLayer.Wind:
                DrawWind(desk);
                break;
            case LookLayer.Effects:
                DrawEffects(desk, effectChoices);
                break;
            default:
                DrawGrade(desk);
                break;
        }
    }

    public static void DrawSwatches(IReadOnlyList<Swatch> shown)
    {
        var side = ImGui.GetTextLineHeight();
        for (var index = 0; index < shown.Count; index++)
        {
            if (index > 0)
            {
                ImGui.SameLine(0f, Kit.Scaled(2f));
            }

            Kit.Swatch($"##swatch{index}", shown[index].Colour, side);
            Kit.Tip(shown[index].Name);
        }

        if (shown.Count == 0)
        {
            ImGui.Dummy(new Vector2(side, side));
        }
    }

    private void DrawSky(EnvironmentDesk desk)
    {
        PropertyGrid.Row("Sky", $"The game has {skies.SkyIds.Count} skies.");
        using (var combo = ImRaii.Combo("##sky", $"Sky {desk.Draft.SkyTextureId}"))
        {
            if (combo)
            {
                foreach (var candidate in skies.SkyIds)
                {
                    if (ImGui.Selectable($"Sky {candidate}", candidate == desk.Draft.SkyTextureId))
                    {
                        desk.Draft = desk.Draft with { SkyTextureId = candidate };
                    }
                }
            }
        }

        var (constellations, constellationCount, starCount, galaxy, starIntensity, moonColour, moonBrightness) = desk.Draft.Stars;
        PropertyGrid.Row("Star count", "About 5 on a clear night.");
        ImGui.DragFloat("##star-count", ref starCount, 0.05f);
        PropertyGrid.Row("Star intensity");
        ImGui.DragFloat("##star-intensity", ref starIntensity, 0.01f);
        PropertyGrid.Row("Constellations");
        ImGui.DragFloat("##constellations", ref constellations, 0.01f);
        PropertyGrid.Row("Constellation count");
        ImGui.DragFloat("##constellation-count", ref constellationCount, 0.01f);
        PropertyGrid.Row("Galaxy");
        ImGui.DragFloat("##galaxy", ref galaxy, 0.01f);
        PropertyGrid.Row("Moon colour");
        ImGui.ColorEdit4("##moon-colour", ref moonColour);
        PropertyGrid.Row("Moon brightness");
        ImGui.DragFloat("##moon-brightness", ref moonBrightness, 0.01f);
        desk.Draft = desk.Draft with
        {
            Stars = new StarLook(constellations, constellationCount, starCount, galaxy, starIntensity, moonColour, moonBrightness),
        };
    }

    private static void DrawLight(EnvironmentDesk desk)
    {
        var (sunlight, moonlight) = desk.Draft.Sun;
        PropertyGrid.Row("Sunlight");
        ImGui.ColorEdit3("##sunlight", ref sunlight, ImGuiColorEditFlags.Hdr | ImGuiColorEditFlags.Float);
        PropertyGrid.Row("Moonlight");
        ImGui.ColorEdit3("##moonlight", ref moonlight, ImGuiColorEditFlags.Hdr | ImGuiColorEditFlags.Float);
        desk.Draft = desk.Draft with { Sun = new SunLook(sunlight, moonlight) };

        var ambientOn = desk.IsOn(LookGroup.Ambient);
        PropertyGrid.Row("Ambient light", "The light in the shadows. No weather sets it.");
        if (ImGui.Checkbox("Set it too##ambient-on", ref ambientOn))
        {
            desk.Switch(LookGroup.Ambient, ambientOn);
        }

        if (!ambientOn)
        {
            return;
        }

        var (colour, saturation) = desk.Draft.Ambient;
        PropertyGrid.Row("Ambient colour");
        ImGui.ColorEdit3("##ambient", ref colour);
        PropertyGrid.Row("Ambient saturation");
        ImGui.DragFloat("##ambient-saturation", ref saturation, 0.01f);
        desk.Draft = desk.Draft with { Ambient = new AmbientLook(colour, saturation) };
    }

    private static void DrawFog(EnvironmentDesk desk)
    {
        var (colour, distance, thickness, opacity) = desk.Draft.Fog;
        PropertyGrid.Row("Colour");
        ImGui.ColorEdit4("##colour", ref colour);
        PropertyGrid.Row("Distance", "Where the fog begins.");
        ImGui.DragFloat("##distance", ref distance, 0.5f);
        PropertyGrid.Row("Thickness");
        ImGui.DragFloat("##thickness", ref thickness, 0.05f);
        PropertyGrid.Row("Opacity");
        ImGui.DragFloat("##opacity", ref opacity, 0.01f, 0f, 1f);
        desk.Draft = desk.Draft with { Fog = new FogLook(colour, distance, thickness, opacity) };
    }

    private static void DrawClouds(EnvironmentDesk desk)
    {
        var (primary, secondary, shadowStop, height, texture, sideTexture) = desk.Draft.Clouds;
        PropertyGrid.Row("Colour");
        ImGui.ColorEdit3("##colour", ref primary);
        PropertyGrid.Row("Shade colour");
        ImGui.ColorEdit3("##shade", ref secondary);
        PropertyGrid.Row("Shadow");
        ImGui.DragFloat("##shadow", ref shadowStop, 0.01f);
        PropertyGrid.Row("Height");
        ImGui.DragFloat("##height", ref height, 0.01f);
        PropertyGrid.Row("Pattern", "A cloud texture number.");
        DragId("##texture", ref texture);
        PropertyGrid.Row("Horizon pattern", "The cloud texture along the horizon.");
        DragId("##side-texture", ref sideTexture);
        desk.Draft = desk.Draft with { Clouds = new CloudLook(primary, secondary, shadowStop, height, texture, sideTexture) };
    }

    private static void DrawRain(EnvironmentDesk desk)
    {
        var (raindrops, intensity, weight, scatter, size, colour) = desk.Draft.Rain;
        PropertyGrid.Row("Raindrops");
        ImGui.DragFloat("##raindrops", ref raindrops, 0.01f);
        PropertyGrid.Row("Intensity");
        ImGui.DragFloat("##intensity", ref intensity, 0.01f);
        PropertyGrid.Row("Weight");
        ImGui.DragFloat("##weight", ref weight, 0.01f);
        PropertyGrid.Row("Scatter");
        ImGui.DragFloat("##scatter", ref scatter, 0.01f);
        PropertyGrid.Row("Size");
        ImGui.DragFloat("##size", ref size, 0.01f);
        PropertyGrid.Row("Colour");
        ImGui.ColorEdit4("##colour", ref colour);
        desk.Draft = desk.Draft with { Rain = new RainLook(raindrops, intensity, weight, scatter, size, colour) };
    }

    private static void DrawParticles(EnvironmentDesk desk)
    {
        var (intensity, weight, spread, speed, size, colour, glow, spin, texture) = desk.Draft.Particles;
        PropertyGrid.Row("Texture", "1 is snow, 3 is petals, 7 is embers.");
        DragId("##texture", ref texture);
        PropertyGrid.Row("Intensity");
        ImGui.DragFloat("##intensity", ref intensity, 0.01f);
        PropertyGrid.Row("Weight");
        ImGui.DragFloat("##weight", ref weight, 0.01f);
        PropertyGrid.Row("Spread");
        ImGui.DragFloat("##spread", ref spread, 0.01f);
        PropertyGrid.Row("Speed");
        ImGui.DragFloat("##speed", ref speed, 0.01f);
        PropertyGrid.Row("Size");
        ImGui.DragFloat("##size", ref size, 0.01f);
        PropertyGrid.Row("Colour");
        ImGui.ColorEdit4("##colour", ref colour);
        PropertyGrid.Row("Glow");
        ImGui.DragFloat("##glow", ref glow, 0.01f);
        PropertyGrid.Row("Spin");
        ImGui.DragFloat("##spin", ref spin, 0.01f);
        desk.Draft = desk.Draft with
        {
            Particles = new ParticleLook(intensity, weight, spread, speed, size, colour, glow, spin, texture),
        };
    }

    private static void DrawWind(EnvironmentDesk desk)
    {
        var (direction, angle, speed) = desk.Draft.Wind;
        PropertyGrid.Row("Direction");
        ImGui.SliderAngle("##direction", ref direction, -180f, 180f);
        PropertyGrid.Row("Angle");
        ImGui.DragFloat("##angle", ref angle, 0.01f);
        PropertyGrid.Row("Speed");
        ImGui.DragFloat("##speed", ref speed, 0.1f, 0f, 50f);
        desk.Draft = desk.Draft with { Wind = new WindLook(direction, angle, speed) };
    }

    // The two effects the game's weather renderer plays, and its lightning. Turning one on switches the layer on.
    private static void DrawEffects(EnvironmentDesk desk, IReadOnlyList<WeatherEffectSlot> choices)
    {
        var effects = desk.Effects;
        var near = DrawSlot("Close by", "Follows the camera: snowfall, rain, blowing sand.", "near", effects.Near, choices);
        var far = DrawSlot("Far off", "Over the whole stage: lightning, fog banks, aurora.", "far", effects.Far, choices);

        var fade = effects.FadeSeconds;
        PropertyGrid.Row("Fade", "How long a change of effect takes.");
        ImGui.SliderFloat("##fade", ref fade, 0f, WeatherEffectsLook.LongestFade, "%.1f s");

        var underRoofs = effects.HiddenUnderRoofs;
        PropertyGrid.Row("Hide under roofs", "Stops some snow and rain falling indoors.");
        ImGui.Checkbox("##roofs", ref underRoofs);

        var rate = effects.FlashRate;
        var flash = effects.FlashColour;
        PropertyGrid.Row("Lightning flashes", "How often the sky flashes.");
        ImGui.SliderFloat("##flash-rate", ref rate, 0f, 1f, rate <= 0f ? "None" : "%.2f");
        if (rate > 0f)
        {
            PropertyGrid.Row("Flash colour");
            ImGui.ColorEdit3("##flash-colour", ref flash, ImGuiColorEditFlags.NoInputs);
            PropertyGrid.Row(string.Empty);
            Kit.MutedWrapped("Guests who haven't allowed flashing won't see the flashes; everything else here still shows for them.");
        }

        var edited = effects with { Near = near, Far = far, FadeSeconds = fade, HiddenUnderRoofs = underRoofs, FlashRate = MathF.Max(rate, 0f), FlashColour = flash };
        if (edited != effects)
        {
            desk.Effects = edited;
            desk.Switch(LookGroup.Effects, !edited.IsEmpty);
        }
    }

    private static WeatherEffectSlot? DrawSlot(string name, string tip, string id, WeatherEffectSlot? slot, IReadOnlyList<WeatherEffectSlot> choices)
    {
        using var scope = ImRaii.PushId(id);
        PropertyGrid.Row(name, tip);
        var removeWidth = slot is null ? 0f : Kit.IconButtonWidth + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - removeWidth, Kit.Scaled(60f)));
        using (var combo = ImRaii.Combo("##effect", slot is null ? "None" : $"{LookLayers.EffectNameOf(slot)} ({slot.Name})", ImGuiComboFlags.HeightLarge))
        {
            if (combo)
            {
                if (ImGui.Selectable("None", slot is null))
                {
                    slot = null;
                }

                foreach (var choice in choices)
                {
                    if (ImGui.Selectable($"{LookLayers.EffectNameOf(choice)}##{choice.Name}", choice.Name == slot?.Name))
                    {
                        slot = slot is null ? choice : slot with { Name = choice.Name };
                    }

                    ImGui.SameLine();
                    Kit.Muted(choice.Name);
                }
            }
        }

        if (slot is null)
        {
            return null;
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Times, "No effect here"))
        {
            return null;
        }

        var tint = slot.Tint;
        var opacity = slot.Opacity;
        var size = slot.Size;
        PropertyGrid.Row("  Tint");
        ImGui.ColorEdit3("##tint", ref tint, ImGuiColorEditFlags.NoInputs);
        PropertyGrid.Row("  Opacity");
        ImGui.SliderFloat("##opacity", ref opacity, 0f, 1f, "%.2f");
        PropertyGrid.Row("  Size");
        ImGui.SliderFloat("##size", ref size, 0.05f, WeatherEffectSlot.LargestSize, "%.2f");
        return slot with { Tint = tint, Opacity = opacity, Size = size };
    }

    private static void DrawGrade(EnvironmentDesk desk)
    {
        var grade = desk.Draft.Grade;
        PropertyGrid.Row("Preset", "A starting point.");
        using (var presets = ImRaii.Combo("##preset", GradePresets.All.FirstOrDefault(preset => preset.Grade == grade)?.Name ?? (grade.IsNeutral ? "None" : "Your own")))
        {
            if (presets)
            {
                if (ImGui.Selectable("None", grade.IsNeutral))
                {
                    grade = GradeLook.Neutral;
                }

                foreach (var preset in GradePresets.All)
                {
                    if (ImGui.Selectable(preset.Name, preset.Grade == grade))
                    {
                        grade = preset.Grade;
                    }

                    Kit.Tip(preset.Description);
                }
            }
        }

        var (hue, saturation, brightness, contrast, tint, tintStrength, sepia, monochrome, crush, gain) = grade;
        PropertyGrid.Row("Saturation", "-1 takes away all colour.");
        ImGui.SliderFloat("##saturation", ref saturation, -1f, 1f, "%.2f");
        PropertyGrid.Row("Brightness");
        ImGui.SliderFloat("##brightness", ref brightness, GradeLimits.LeastBrightness, GradeLimits.MostBrightness, "%.2f");
        PropertyGrid.Row("Contrast");
        ImGui.SliderFloat("##contrast", ref contrast, -GradeLimits.MostContrast, GradeLimits.MostContrast, "%.2f");
        PropertyGrid.Row("Tint", "Washes everything. Never darker than dim grey.");
        ImGui.ColorEdit3("##tint", ref tint, ImGuiColorEditFlags.NoInputs);
        PropertyGrid.Row("Tint strength");
        ImGui.SliderFloat("##tint-strength", ref tintStrength, 0f, GradeLimits.MostTintStrength, "%.2f");
        PropertyGrid.Row("Sepia");
        ImGui.SliderFloat("##sepia", ref sepia, 0f, 1f, "%.2f");
        PropertyGrid.Row("Monochrome");
        ImGui.SliderFloat("##monochrome", ref monochrome, 0f, 1f, "%.2f");
        PropertyGrid.Row("Hue", "Degrees round the colour wheel.");
        ImGui.SliderFloat("##hue", ref hue, -GradeLimits.WidestHue, GradeLimits.WidestHue, "%.0f");
        PropertyGrid.Row("Crush blacks");
        ImGui.SliderFloat("##crush", ref crush, 0f, GradeLimits.MostCrush, "%.2f");
        PropertyGrid.Row("Lift whites");
        ImGui.SliderFloat("##gain", ref gain, 0f, GradeLimits.MostGain, "%.2f");
        grade = GradeLimits.Enforce(new GradeLook(hue, saturation, brightness, contrast, tint, tintStrength, sepia, monochrome, crush, gain));
        desk.Draft = desk.Draft with { Grade = grade };

        PropertyGrid.Row("Roughly", "Skin, leaves and sky under this grade.");
        DrawSwatches(LookSwatches.Of(new EnvironmentOverride(Grade: grade)));
    }

    private static void DragId(string id, ref uint value)
    {
        var number = (int)Math.Min(value, int.MaxValue);
        if (ImGui.DragInt(id, ref number, 0.1f, 0, int.MaxValue))
        {
            value = (uint)Math.Max(number, 0);
        }
    }
}
