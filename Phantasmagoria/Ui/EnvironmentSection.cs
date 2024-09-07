using System.Numerics;
using ImGuiNET;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Safety;

namespace Phantasmagoria.Ui;

internal sealed class EnvironmentSection(
    CapabilityRegistry capabilities,
    EnvironmentDirector director,
    LiveStateController liveState,
    TimeAndWeatherHooks timeAndWeather,
    SkyCatalogue skies,
    WeatherCatalogue weathers) : IProofSection
{
    private const float SecondsPerHour = 3600f;

    private bool overrideFog;
    private bool overrideAmbient;
    private bool overrideSky;
    private bool overrideTime;
    private bool overrideWeather;
    private bool onlyThisZonesWeather = true;
    private FogLook fog = new(new Vector4(0.6f, 0.1f, 0.1f, 1f), Distance: 30f, Thickness: 1f, Opacity: 0.5f);
    private AmbientLook ambient = new(new Vector3(0.3f, 0.2f, 0.5f), Saturation: 1f);
    private uint sky;
    private float hour = 0f;
    private WeatherEntry? weather;

    public string Title => "Environment";

    public void Draw()
    {
        using (new DisabledUnless(capabilities.IsUsable(CapabilityId.EnvironmentOverride)))
        {
            if (ImGui.Button("Copy the real environment"))
            {
                var real = director.LastReal;
                fog = real.Fog;
                ambient = real.Ambient;
                sky = real.SkyTextureId;
                hour = director.LastRealDayTimeSeconds / SecondsPerHour;
            }

            DrawFog();
            DrawAmbient();
            DrawSky();
        }

        using (new DisabledUnless(capabilities.IsUsable(CapabilityId.TimeAndWeather)))
        {
            DrawTime();
            DrawWeather();
        }

        director.Target = new EnvironmentOverride(
            overrideFog ? fog : null,
            overrideAmbient ? ambient : null,
            overrideSky ? sky : null,
            overrideTime ? hour * SecondsPerHour : null,
            overrideWeather ? weather?.Id : null);
        liveState.OverrideRequested = !director.Target.IsEmpty;
    }

    private void DrawFog()
    {
        ImGui.Checkbox("Override fog", ref overrideFog);
        var (color, distance, thickness, opacity) = fog;
        ImGui.ColorEdit4("Fog colour", ref color);
        ImGui.DragFloat("Fog distance", ref distance, 0.5f);
        ImGui.DragFloat("Fog thickness", ref thickness, 0.05f);
        ImGui.DragFloat("Fog opacity", ref opacity, 0.01f);
        fog = new FogLook(color, distance, thickness, opacity);
    }

    private void DrawAmbient()
    {
        ImGui.Checkbox("Override ambient light", ref overrideAmbient);
        var (color, saturation) = ambient;
        ImGui.ColorEdit3("Ambient colour", ref color);
        ImGui.DragFloat("Ambient saturation", ref saturation, 0.01f);
        ambient = new AmbientLook(color, saturation);
    }

    private void DrawSky()
    {
        ImGui.Checkbox("Override sky", ref overrideSky);
        if (!ImGui.BeginCombo("Sky", $"Sky {sky}  ({skies.SkyIds.Count} available)"))
        {
            return;
        }

        foreach (var candidate in skies.SkyIds)
        {
            if (ImGui.Selectable($"Sky {candidate}", candidate == sky))
            {
                sky = candidate;
            }
        }

        ImGui.EndCombo();
    }

    private void DrawTime()
    {
        ImGui.Checkbox("Override time of day", ref overrideTime);
        ImGui.SliderFloat("Hour", ref hour, 0f, 24f, "%.2f");
        ImGui.Text($"Real time of day {director.LastRealDayTimeSeconds / SecondsPerHour:0.00} h");
    }

    private void DrawWeather()
    {
        ImGui.Checkbox("Override weather", ref overrideWeather);
        ImGui.Checkbox("Only this zone's weather", ref onlyThisZonesWeather);

        var choices = onlyThisZonesWeather ? weathers.InThisZone() : weathers.Everywhere;
        if (ImGui.BeginCombo("Weather", weather is null ? "Choose…" : $"{weather.Name} ({weather.Id})"))
        {
            foreach (var candidate in choices)
            {
                if (ImGui.Selectable($"{candidate.Name} ({candidate.Id})##{candidate.Id}", candidate == weather))
                {
                    weather = candidate;
                }
            }

            ImGui.EndCombo();
        }

        ImGui.Text($"Real weather id {timeAndWeather.RealWeather}; this zone offers {weathers.InThisZone().Count}");
    }
}
