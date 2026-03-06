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
        if (Kit.Button("Copy the real world", "Fill every group with what the game shows here now. Nothing is switched on.", whyNot))
        {
            board.CopyTheRealWorld();
        }

        Kit.NextInRow(Kit.ButtonWidth("All on"));
        if (Kit.Button("All on", "Switch on every look group.", whyNot))
        {
            Desk.SwitchEveryLook(true);
        }

        Kit.NextInRow(Kit.ButtonWidth("All off"));
        if (Kit.Button("All off", "Switch everything off, time and weather too: the game's own environment shows.", Desk.SwitchedOnCount == 0 ? "Nothing is switched on." : null))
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

        Kit.Tip(whyNot ?? (on ? "On: everyone here sees your values." : "Off: the game's own shows. The values are kept."));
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

        var (colour, saturation) = Desk.Draft.Ambient;
        PropertyGrid.Row("Colour");
        ImGui.ColorEdit3("##colour", ref colour);
        PropertyGrid.Row("Saturation");
        ImGui.DragFloat("##saturation", ref saturation, 0.01f);
        Desk.Draft = Desk.Draft with { Ambient = new AmbientLook(colour, saturation) };
    }
}
