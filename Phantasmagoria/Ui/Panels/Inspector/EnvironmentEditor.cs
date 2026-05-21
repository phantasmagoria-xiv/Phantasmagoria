using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// Every channel of the stage's environment. A group's switch decides whether guests see your values or the game's own.
internal sealed class EnvironmentEditor(
    Workbench bench,
    EnvironmentBoard board,
    SkyCatalogue skies,
    WeatherCatalogue weathers,
    TimeAndWeatherHooks timeAndWeather)
{
    private const float SecondsPerHour = 3600f;

    private (byte? Id, string Name) weatherShown = (null, "Choose…");

    private EnvironmentDesk Desk => board.Desk;

    public void Draw()
    {
        if (board.IsHeldElsewhere)
        {
            Kit.Notice(FontAwesomeIcon.Lock, "The environment is held elsewhere right now.", Palette.Caution);
            return;
        }

        board.FollowTheScene();
        var whyNoLooks = bench.WhyNoEditing(CapabilityId.EnvironmentOverride);
        var whyNoTime = bench.WhyNoEditing(CapabilityId.TimeAndWeather);
        DrawShortcuts(whyNoLooks);

        DrawFog(whyNoLooks);
        DrawAmbient(whyNoLooks);
        DrawSky(whyNoLooks);
        DrawSun(whyNoLooks);
        DrawStars(whyNoLooks);
        DrawClouds(whyNoLooks);
        DrawRain(whyNoLooks);
        DrawParticles(whyNoLooks);
        DrawWind(whyNoLooks);
        DrawTime(whyNoTime);
        DrawWeather(whyNoTime);
        board.WriteChanges();
    }

    private void DrawShortcuts(string? whyNot)
    {
        if (Kit.Button("Copy from the game", "Fills every group with what the game shows here now. Nothing is switched on.", whyNot))
        {
            board.CopyTheRealWorld();
        }

        Kit.NextInRow(Kit.ButtonWidth("All on"));
        if (Kit.Button("All on", "Switch on every group.", whyNot))
        {
            Desk.SwitchEveryLook(true);
        }

        Kit.NextInRow(Kit.ButtonWidth("All off"));
        if (Kit.Button("All off", "Switch everything off, including time and weather. The game's own environment shows.", Desk.SwitchedOnCount == 0 ? "Nothing is switched on." : null))
        {
            Desk.SwitchEverythingOff();
        }
    }

    // A switch and a foldable name. The group's controls are shown when this gives true, inside a property grid of their own.
    private bool Group(LookGroup group, string name, string? whyNot)
    {
        var on = Desk.IsOn(group);
        using (ImRaii.PushId((int)group))
        using (ImRaii.Disabled(whyNot is not null))
        {
            if (ImGui.Checkbox("##on", ref on))
            {
                Desk.Switch(group, on);
            }
        }

        Kit.Tip(whyNot ?? (on ? "On: everyone here sees your values." : "Off: the game's own values show. Yours are kept."));
        ImGui.SameLine();
        using var ink = ImRaii.PushColor(ImGuiCol.Text, on ? Palette.Text : Palette.Muted);
        return ImGui.CollapsingHeader(name);
    }

    private void DrawFog(string? whyNot)
    {
        if (!Group(LookGroup.Fog, "Fog", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("fog");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        var (colour, distance, thickness, opacity) = Desk.Draft.Fog;
        PropertyGrid.Row("Colour");
        ImGui.ColorEdit4("##colour", ref colour);
        PropertyGrid.Row("Distance", "Where the fog begins.");
        ImGui.DragFloat("##distance", ref distance, 0.5f);
        PropertyGrid.Row("Thickness");
        ImGui.DragFloat("##thickness", ref thickness, 0.05f);
        PropertyGrid.Row("Opacity");
        ImGui.DragFloat("##opacity", ref opacity, 0.01f, 0f, 1f);
        Desk.Draft = Desk.Draft with { Fog = new FogLook(colour, distance, thickness, opacity) };
    }

    private void DrawAmbient(string? whyNot)
    {
        if (!Group(LookGroup.Ambient, "Ambient light", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("ambient");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        var (colour, saturation) = Desk.Draft.Ambient;
        PropertyGrid.Row("Colour");
        ImGui.ColorEdit3("##colour", ref colour);
        PropertyGrid.Row("Saturation");
        ImGui.DragFloat("##saturation", ref saturation, 0.01f);
        Desk.Draft = Desk.Draft with { Ambient = new AmbientLook(colour, saturation) };
    }

    private void DrawSky(string? whyNot)
    {
        if (!Group(LookGroup.Sky, "Sky", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("sky");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        PropertyGrid.Row("Sky", $"{skies.SkyIds.Count} skies are in the game.");
        using var combo = ImRaii.Combo("##sky", $"Sky {Desk.Draft.SkyTextureId}");
        if (!combo)
        {
            return;
        }

        foreach (var candidate in skies.SkyIds)
        {
            if (ImGui.Selectable($"Sky {candidate}", candidate == Desk.Draft.SkyTextureId))
            {
                Desk.Draft = Desk.Draft with { SkyTextureId = candidate };
            }
        }
    }

    private void DrawSun(string? whyNot)
    {
        if (!Group(LookGroup.Sun, "Sun and moon light", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("sun");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        var (sunlight, moonlight) = Desk.Draft.Sun;
        PropertyGrid.Row("Sunlight");
        ImGui.ColorEdit3("##sunlight", ref sunlight, ImGuiColorEditFlags.Hdr | ImGuiColorEditFlags.Float);
        PropertyGrid.Row("Moonlight");
        ImGui.ColorEdit3("##moonlight", ref moonlight, ImGuiColorEditFlags.Hdr | ImGuiColorEditFlags.Float);
        Desk.Draft = Desk.Draft with { Sun = new SunLook(sunlight, moonlight) };
    }

    private void DrawStars(string? whyNot)
    {
        if (!Group(LookGroup.Stars, "Stars and moon", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("stars");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        var (constellations, constellationCount, starCount, galaxy, starIntensity, moonColour, moonBrightness) = Desk.Draft.Stars;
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
        Desk.Draft = Desk.Draft with
        {
            Stars = new StarLook(constellations, constellationCount, starCount, galaxy, starIntensity, moonColour, moonBrightness),
        };
    }

    private void DrawClouds(string? whyNot)
    {
        if (!Group(LookGroup.Clouds, "Clouds", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("clouds");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        var (primary, secondary, shadowStop, height, texture, sideTexture) = Desk.Draft.Clouds;
        PropertyGrid.Row("Colour");
        ImGui.ColorEdit3("##colour", ref primary);
        PropertyGrid.Row("Shade colour");
        ImGui.ColorEdit3("##shade", ref secondary);
        PropertyGrid.Row("Shadow");
        ImGui.DragFloat("##shadow", ref shadowStop, 0.01f);
        PropertyGrid.Row("Height");
        ImGui.DragFloat("##height", ref height, 0.01f);
        PropertyGrid.Row("Texture", "The number of a cloud texture in the game.");
        DragId("##texture", ref texture);
        PropertyGrid.Row("Horizon texture", "The number of the cloud texture along the horizon.");
        DragId("##side-texture", ref sideTexture);
        Desk.Draft = Desk.Draft with { Clouds = new CloudLook(primary, secondary, shadowStop, height, texture, sideTexture) };
    }

    private void DrawRain(string? whyNot)
    {
        if (!Group(LookGroup.Rain, "Rain", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("rain");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        var (raindrops, intensity, weight, scatter, size, colour) = Desk.Draft.Rain;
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
        Desk.Draft = Desk.Draft with { Rain = new RainLook(raindrops, intensity, weight, scatter, size, colour) };
    }

    private void DrawParticles(string? whyNot)
    {
        if (!Group(LookGroup.Particles, "Particles (snow, dust, petals)", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("particles");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        var (intensity, weight, spread, speed, size, colour, glow, spin, texture) = Desk.Draft.Particles;
        PropertyGrid.Row("Texture", "The number of a particle texture in the game: 1 is snow.");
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
        Desk.Draft = Desk.Draft with
        {
            Particles = new ParticleLook(intensity, weight, spread, speed, size, colour, glow, spin, texture),
        };
    }

    private void DrawWind(string? whyNot)
    {
        if (!Group(LookGroup.Wind, "Wind", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("wind");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        var (direction, angle, speed) = Desk.Draft.Wind;
        PropertyGrid.Row("Direction");
        ImGui.SliderAngle("##direction", ref direction, -180f, 180f);
        PropertyGrid.Row("Angle");
        ImGui.DragFloat("##angle", ref angle, 0.01f);
        PropertyGrid.Row("Speed");
        ImGui.DragFloat("##speed", ref speed, 0.1f, 0f, 50f);
        Desk.Draft = Desk.Draft with { Wind = new WindLook(direction, angle, speed) };
    }

    private void DrawTime(string? whyNot)
    {
        if (!Group(LookGroup.Time, "Time of day", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("time");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        var hour = Desk.DayTimeSeconds / SecondsPerHour;
        PropertyGrid.Row("Hour", $"The game's own time here is {StageTitle.ClockOf(board.RealDayTimeSeconds)}.");
        if (ImGui.SliderFloat("##hour", ref hour, 0f, 24f, StageTitle.ClockOf(Desk.DayTimeSeconds)))
        {
            Desk.DayTimeSeconds = hour * SecondsPerHour;
        }
    }

    private void DrawWeather(string? whyNot)
    {
        if (!Group(LookGroup.Weather, "Weather", whyNot))
        {
            return;
        }

        using var grid = new PropertyGrid("weather");
        if (!grid.Shown)
        {
            return;
        }

        using var unusable = ImRaii.Disabled(whyNot is not null);

        if (weatherShown.Id != Desk.WeatherId)
        {
            var id = Desk.WeatherId;
            weatherShown = (id, weathers.Everywhere.FirstOrDefault(entry => entry.Id == id)?.Name ?? "Choose…");
        }

        PropertyGrid.Row("Weather", $"One of this area's own weathers. The game's own weather here is number {timeAndWeather.RealWeather}.");
        using var combo = ImRaii.Combo("##weather", weatherShown.Name);
        if (!combo)
        {
            return;
        }

        foreach (var candidate in weathers.InThisZone())
        {
            if (ImGui.Selectable($"{candidate.Name}##{candidate.Id}", candidate.Id == Desk.WeatherId))
            {
                Desk.WeatherId = candidate.Id;
            }
        }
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
