using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Diagnostics;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui;

internal sealed class EnvironmentSection(
    CapabilityRegistry capabilities,
    EnvironmentDirector director,
    TimeAndWeatherHooks timeAndWeather,
    SkyCatalogue skies,
    WeatherCatalogue weathers,
    RemoteDirection remote,
    SceneRealiser realiser,
    LookStore lookStore) : IProofSection
{
    private const float SecondsPerHour = 3600f;
    private const int LookNameLength = 48;

    private bool overrideFog;
    private bool overrideAmbient;
    private bool overrideSky;
    private bool overrideSun;
    private bool overrideStars;
    private bool overrideClouds;
    private bool overrideRain;
    private bool overrideParticles;
    private bool overrideWind;
    private bool overrideTime;
    private bool overrideWeather;

    private EnvironmentSample draft = new(
        new FogLook(new Vector4(0.6f, 0.1f, 0.1f, 1f), Distance: 30f, Thickness: 1f, Opacity: 0.5f),
        new AmbientLook(new Vector3(0.3f, 0.2f, 0.5f), Saturation: 1f),
        SkyTextureId: 0);

    private float dayTimeSeconds;
    private EnvironmentOverride published = EnvironmentOverride.Nothing;
    private WeatherEntry? weather;
    private string lookName = string.Empty;
    private SavedLook? chosenLook;
    private StarterLook chosenStarter = StarterLooks.All[0];

    public string Title => "Environment";

    public void Draw()
    {
        if (remote.Held is not null)
        {
            ImGui.Text("Held elsewhere");
            return;
        }

        if (realiser.Stage is null)
        {
            ImGui.Text("No stage here. Scenes exist only inside a house or on its yard.");
            return;
        }

        if (realiser.Editor.Current.Environment != published)
        {
            Adopt(realiser.Editor.Current.Environment);
        }

        using (new DisabledUnless(capabilities.IsUsable(CapabilityId.EnvironmentOverride)))
        {
            DrawLooks();
            DrawFog();
            DrawAmbient();
            DrawSky();
            DrawSun();
            DrawStars();
            DrawClouds();
            DrawRain();
            DrawParticles();
            DrawWind();
        }

        using (new DisabledUnless(capabilities.IsUsable(CapabilityId.TimeAndWeather)))
        {
            DrawTime();
            DrawWeather();
        }

        Publish(new EnvironmentOverride(
            overrideFog ? draft.Fog : null,
            overrideAmbient ? draft.Ambient : null,
            overrideSky ? draft.SkyTextureId : null,
            overrideTime ? dayTimeSeconds : null,
            overrideWeather ? weather?.Id : null,
            overrideSun ? draft.Sun : null,
            overrideStars ? draft.Stars : null,
            overrideClouds ? draft.Clouds : null,
            overrideRain ? draft.Rain : null,
            overrideParticles ? draft.Particles : null,
            overrideWind ? draft.Wind : null));
    }

    private void Publish(EnvironmentOverride edited)
    {
        if (edited == published)
        {
            return;
        }

        published = edited;
        realiser.Editor.Apply(scene => scene with { Environment = edited }, gesture: "environment");
    }

    private void Adopt(EnvironmentOverride saved)
    {
        published = saved;
        Wear(saved);

        overrideTime = saved.DayTimeSeconds is not null;
        dayTimeSeconds = saved.DayTimeSeconds ?? dayTimeSeconds;
        overrideWeather = saved.WeatherId is not null;
        weather = weathers.Everywhere.FirstOrDefault(entry => entry.Id == saved.WeatherId) ?? weather;
    }

    private void DrawLooks()
    {
        if (ImGui.Button("Copy the real environment"))
        {
            draft = director.LastReal;
            dayTimeSeconds = director.LastRealDayTimeSeconds;
        }

        ImGui.SameLine();
        if (ImGui.Button("Override everything"))
        {
            OverrideEveryLookChannel(true);
        }

        ImGui.SameLine();
        if (ImGui.Button("Override nothing"))
        {
            OverrideEveryLookChannel(false);
            overrideTime = overrideWeather = false;
        }

        DrawStarterLooks();

        ImGui.InputTextWithHint("Look name", "e.g. Blizzard", ref lookName, LookNameLength);
        ImGui.SameLine();
        if (ImGui.Button("Save as look") && lookName.Trim().Length > 0)
        {
            lookStore.Library.Save(lookName, draft);
            lookStore.Persist();
        }

        if (ImGui.BeginCombo("Saved looks", chosenLook?.Name ?? $"{lookStore.Library.Looks.Count} saved"))
        {
            foreach (var look in lookStore.Library.Looks)
            {
                if (ImGui.Selectable(look.Name, look == chosenLook))
                {
                    chosenLook = look;
                }
            }

            ImGui.EndCombo();
        }

        using (new DisabledUnless(chosenLook is not null))
        {
            if (ImGui.Button("Wear look") && chosenLook is not null)
            {
                draft = chosenLook.Look;
                lookName = chosenLook.Name;
                OverrideEveryLookChannel(true);
            }

            ImGui.SameLine();
            if (ImGui.Button("Delete look") && chosenLook is not null)
            {
                lookStore.Library.Remove(chosenLook.Name);
                lookStore.Persist();
                chosenLook = null;
            }
        }
    }

    private void DrawStarterLooks()
    {
        if (ImGui.BeginCombo("Starter looks", chosenStarter.Name))
        {
            foreach (var starter in StarterLooks.All)
            {
                if (ImGui.Selectable(starter.Name, starter == chosenStarter))
                {
                    chosenStarter = starter;
                }
            }

            ImGui.EndCombo();
        }

        ImGui.SameLine();
        if (ImGui.Button("Wear starter"))
        {
            Wear(chosenStarter.Channels);
        }
    }

    private void Wear(EnvironmentOverride channels)
    {
        draft = new EnvironmentSample(
            channels.Fog ?? draft.Fog,
            channels.Ambient ?? draft.Ambient,
            channels.SkyTextureId ?? draft.SkyTextureId,
            channels.Sun ?? draft.Sun,
            channels.Stars ?? draft.Stars,
            channels.Clouds ?? draft.Clouds,
            channels.Rain ?? draft.Rain,
            channels.Particles ?? draft.Particles,
            channels.Wind ?? draft.Wind);

        overrideFog = channels.Fog is not null;
        overrideAmbient = channels.Ambient is not null;
        overrideSky = channels.SkyTextureId is not null;
        overrideSun = channels.Sun is not null;
        overrideStars = channels.Stars is not null;
        overrideClouds = channels.Clouds is not null;
        overrideRain = channels.Rain is not null;
        overrideParticles = channels.Particles is not null;
        overrideWind = channels.Wind is not null;
    }

    private void OverrideEveryLookChannel(bool on) =>
        overrideFog = overrideAmbient = overrideSky = overrideSun = overrideStars =
            overrideClouds = overrideRain = overrideParticles = overrideWind = on;

    private void DrawFog()
    {
        ImGui.Checkbox("Override fog", ref overrideFog);
        if (!ImGui.TreeNode("Fog"))
        {
            return;
        }

        var (color, distance, thickness, opacity) = draft.Fog;
        ImGui.ColorEdit4("Fog colour", ref color);
        ImGui.DragFloat("Fog distance", ref distance, 0.5f);
        ImGui.DragFloat("Fog thickness", ref thickness, 0.05f);
        ImGui.DragFloat("Fog opacity", ref opacity, 0.01f);
        draft = draft with { Fog = new FogLook(color, distance, thickness, opacity) };
        ImGui.TreePop();
    }

    private void DrawAmbient()
    {
        ImGui.Checkbox("Override ambient light", ref overrideAmbient);
        if (!ImGui.TreeNode("Ambient light"))
        {
            return;
        }

        var (color, saturation) = draft.Ambient;
        ImGui.ColorEdit3("Ambient colour", ref color);
        ImGui.DragFloat("Ambient saturation", ref saturation, 0.01f);
        draft = draft with { Ambient = new AmbientLook(color, saturation) };
        ImGui.TreePop();
    }

    private void DrawSky()
    {
        ImGui.Checkbox("Override sky", ref overrideSky);
        if (!ImGui.BeginCombo("Sky", $"Sky {draft.SkyTextureId}  ({skies.SkyIds.Count} available)"))
        {
            return;
        }

        foreach (var candidate in skies.SkyIds)
        {
            if (ImGui.Selectable($"Sky {candidate}", candidate == draft.SkyTextureId))
            {
                draft = draft with { SkyTextureId = candidate };
            }
        }

        ImGui.EndCombo();
    }

    private void DrawSun()
    {
        ImGui.Checkbox("Override sun and moon light", ref overrideSun);
        if (!ImGui.TreeNode("Sun and moon light"))
        {
            return;
        }

        var (sunlight, moonlight) = draft.Sun;
        ImGui.ColorEdit3("Sunlight", ref sunlight, ImGuiColorEditFlags.Hdr | ImGuiColorEditFlags.Float);
        ImGui.ColorEdit3("Moonlight", ref moonlight, ImGuiColorEditFlags.Hdr | ImGuiColorEditFlags.Float);
        draft = draft with { Sun = new SunLook(sunlight, moonlight) };
        ImGui.TreePop();
    }

    private void DrawStars()
    {
        ImGui.Checkbox("Override stars and moon", ref overrideStars);
        if (!ImGui.TreeNode("Stars and moon"))
        {
            return;
        }

        var stars = draft.Stars;
        var (constellations, constellationCount, starCount, galaxy, starIntensity, moonColor, moonBrightness) = stars;
        ImGui.DragFloat("Star count (main control, about 5 at night)", ref starCount, 0.05f);
        ImGui.DragFloat("Star intensity", ref starIntensity, 0.01f);
        ImGui.DragFloat("Constellation intensity", ref constellations, 0.01f);
        ImGui.DragFloat("Constellation count", ref constellationCount, 0.01f);
        ImGui.DragFloat("Galaxy intensity", ref galaxy, 0.01f);
        ImGui.ColorEdit4("Moon colour", ref moonColor);
        ImGui.DragFloat("Moon brightness", ref moonBrightness, 0.01f);
        draft = draft with
        {
            Stars = new StarLook(constellations, constellationCount, starCount, galaxy, starIntensity, moonColor, moonBrightness),
        };
        ImGui.TreePop();
    }

    private void DrawClouds()
    {
        ImGui.Checkbox("Override clouds", ref overrideClouds);
        if (!ImGui.TreeNode("Clouds"))
        {
            return;
        }

        var (primary, secondary, shadowStop, height, texture, sideTexture) = draft.Clouds;
        ImGui.ColorEdit3("Cloud colour", ref primary);
        ImGui.ColorEdit3("Cloud shade colour", ref secondary);
        ImGui.DragFloat("Cloud shadow", ref shadowStop, 0.01f);
        ImGui.DragFloat("Cloud height", ref height, 0.01f);
        DragId("Cloud texture", ref texture);
        DragId("Horizon cloud texture", ref sideTexture);
        draft = draft with { Clouds = new CloudLook(primary, secondary, shadowStop, height, texture, sideTexture) };
        ImGui.TreePop();
    }

    private void DrawRain()
    {
        ImGui.Checkbox("Override rain", ref overrideRain);
        if (!ImGui.TreeNode("Rain"))
        {
            return;
        }

        var (raindrops, intensity, weight, scatter, size, color) = draft.Rain;
        ImGui.DragFloat("Raindrops", ref raindrops, 0.01f);
        ImGui.DragFloat("Rain intensity", ref intensity, 0.01f);
        ImGui.DragFloat("Rain weight", ref weight, 0.01f);
        ImGui.DragFloat("Rain scatter", ref scatter, 0.01f);
        ImGui.DragFloat("Rain size", ref size, 0.01f);
        ImGui.ColorEdit4("Rain colour", ref color);
        draft = draft with { Rain = new RainLook(raindrops, intensity, weight, scatter, size, color) };
        ImGui.TreePop();
    }

    private void DrawParticles()
    {
        ImGui.Checkbox("Override particles (snow, dust, petals)", ref overrideParticles);
        if (!ImGui.TreeNode("Particles"))
        {
            return;
        }

        var (intensity, weight, spread, speed, size, color, glow, spin, texture) = draft.Particles;
        DragId("Particle texture", ref texture);
        ImGui.DragFloat("Particle intensity", ref intensity, 0.01f);
        ImGui.DragFloat("Particle weight", ref weight, 0.01f);
        ImGui.DragFloat("Particle spread", ref spread, 0.01f);
        ImGui.DragFloat("Particle speed", ref speed, 0.01f);
        ImGui.DragFloat("Particle size", ref size, 0.01f);
        ImGui.ColorEdit4("Particle colour", ref color);
        ImGui.DragFloat("Particle glow", ref glow, 0.01f);
        ImGui.DragFloat("Particle spin", ref spin, 0.01f);
        draft = draft with
        {
            Particles = new ParticleLook(intensity, weight, spread, speed, size, color, glow, spin, texture),
        };
        ImGui.TreePop();
    }

    private void DrawWind()
    {
        ImGui.Checkbox("Override wind", ref overrideWind);
        if (!ImGui.TreeNode("Wind"))
        {
            return;
        }

        var (direction, angle, speed) = draft.Wind;
        ImGui.SliderFloat("Wind direction (radians)", ref direction, -MathF.PI, MathF.PI);
        ImGui.DragFloat("Wind angle", ref angle, 0.01f);
        ImGui.DragFloat("Wind speed", ref speed, 0.1f, 0f, 50f);
        draft = draft with { Wind = new WindLook(direction, angle, speed) };
        ImGui.TreePop();
    }

    private void DrawTime()
    {
        ImGui.Checkbox("Override time of day", ref overrideTime);
        var hour = dayTimeSeconds / SecondsPerHour;
        if (ImGui.SliderFloat("Hour", ref hour, 0f, 24f, "%.2f"))
        {
            dayTimeSeconds = hour * SecondsPerHour;
        }

        ImGui.Text($"Real time of day {director.LastRealDayTimeSeconds / SecondsPerHour:0.00} h");
    }

    private void DrawWeather()
    {
        ImGui.Checkbox("Override with one of this zone's weathers", ref overrideWeather);
        if (ImGui.BeginCombo("Zone weather", weather is null ? "Choose…" : $"{weather.Name} ({weather.Id})"))
        {
            foreach (var candidate in weathers.InThisZone())
            {
                if (ImGui.Selectable($"{candidate.Name} ({candidate.Id})##{candidate.Id}", candidate == weather))
                {
                    weather = candidate;
                }
            }

            ImGui.EndCombo();
        }

        ImGui.Text($"Real weather id {timeAndWeather.RealWeather}");
    }

    private static void DragId(string label, ref uint id)
    {
        var value = (int)id;
        if (ImGui.DragInt(label, ref value, 0.1f, 0, int.MaxValue))
        {
            id = (uint)Math.Max(value, 0);
        }
    }
}
