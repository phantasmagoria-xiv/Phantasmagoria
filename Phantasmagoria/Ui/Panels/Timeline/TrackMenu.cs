using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Timeline;

// The menu that gives a cue a new track: from what is selected in the studio, or from everything the stage holds.
internal sealed class TrackMenu(Workbench bench, CueDeck deck, CueWords words)
{
    public const string Id = "add-track";

    private int additions;

    public void Draw(Cue cue, int playheadMs)
    {
        using var menu = ImRaii.Popup(Id);
        if (!menu)
        {
            return;
        }

        var room = CueLimits.TracksInACue - cue.Tracks.Count;
        if (room <= 0)
        {
            Kit.Muted($"Most tracks in a cue: {CueLimits.TracksInACue}.");
            return;
        }

        DrawFromSelection(cue, playheadMs, room);
        ImGui.Separator();
        Offer(cue, playheadMs, CueTargetNames.HouseLights, [CueTarget.HouseLights], room);
        DrawEnvironment(cue, playheadMs, room);
        DrawZones(cue, playheadMs, room);
        DrawItems(cue, playheadMs, room);
    }

    private void DrawFromSelection(Cue cue, int playheadMs, int room)
    {
        var scene = bench.Scene;
        var chosen = bench.Selection.All;
        Kit.Heading("From the selection");
        if (chosen.Count == 0)
        {
            Kit.Muted("Select items in the outliner to list them here.");
            return;
        }

        var lights = scene.Lights.Where(light => chosen.Contains(light.Id)).Select(light => light.Id).ToArray();
        if (lights.Length > 0)
        {
            var whose = lights.Length == 1 ? "the selected light" : $"the {lights.Length} selected lights";
            Offer(cue, playheadMs, $"Intensity of {whose}", [.. lights.Select(CueTarget.IntensityOf)], room);
            Offer(cue, playheadMs, $"Colour of {whose}", [.. lights.Select(CueTarget.ColourOf)], room);
        }

        var effects = scene.Effects.Where(effect => chosen.Contains(effect.Id)).Select(effect => effect.Id).ToArray();
        if (effects.Length > 0)
        {
            DrawEffect(cue, playheadMs, room, effects, effects.Length == 1 ? "the selected effect" : $"the {effects.Length} selected effects");
        }

        var zones = scene.Zones.Where(zone => chosen.Contains(zone.Id)).ToArray();
        if (zones.Length > 0)
        {
            DrawZone(cue, playheadMs, room, zones, zones.Length == 1 ? "the selected zone" : $"the {zones.Length} selected zones");
        }

        var items = scene.Ids().Where(id => chosen.Contains(id) && scene.ZoneWith(id) is null).ToArray();
        if (items.Length > 0)
        {
            Offer(cue, playheadMs, items.Length == 1 ? "Show or hide the selected item" : $"Show or hide the {items.Length} selected items", [.. items.Select(CueTarget.Showing)], room);
        }

        if (bench.Facts.SharedGroup is { } group)
        {
            Offer(cue, playheadMs, $"Show or hide group {group}", [CueTarget.ShowingGroup(group)], room);
        }

        var switchable = scene.Furnishings.Where(furnishing => chosen.Contains(furnishing.Id) && words.StatesOf(furnishing.Id).CanBeSwitched).Select(furnishing => furnishing.Id).ToArray();
        if (switchable.Length > 0)
        {
            var whose = switchable.Length == 1 ? "State of the selected furnishing" : $"State of the {switchable.Length} selected furnishings";
            Offer(cue, playheadMs, whose, [.. switchable.Select(CueTarget.StateOf)], room);
            Kit.Tip("A lamp lit or dark, a lid open or closed. Reverts when the cue stops.");
        }
    }

    private void DrawEnvironment(Cue cue, int playheadMs, int room)
    {
        using var environment = ImRaii.Menu("Environment");
        if (!environment)
        {
            return;
        }

        foreach (var (name, channels) in CueTargetNames.EnvironmentGroups)
        {
            using var group = ImRaii.Menu(name);
            if (!group)
            {
                continue;
            }

            foreach (var channel in channels)
            {
                Offer(cue, playheadMs, CueTargetNames.Of(channel), [CueTarget.Of(channel)], room);
            }
        }
    }

    private void DrawZones(Cue cue, int playheadMs, int room)
    {
        var zones = bench.Outline.Where(item => item.Kind == OutlineKind.Zone).ToArray();
        using var menu = ImRaii.Menu("Zones", zones.Length > 0);
        if (!menu)
        {
            return;
        }

        foreach (var entry in zones)
        {
            using var one = ImRaii.Menu($"{entry.Label}##{entry.Id}");
            if (one.Success && bench.Scene.ZoneWith(entry.Id) is { } zone)
            {
                DrawZone(cue, playheadMs, room, [zone], "this zone");
            }
        }
    }

    // A zone can be switched on and off or faded, moved, sized, and have any channel of its look changed.
    // Several zones at once each get their own track.
    private void DrawZone(Cue cue, int playheadMs, int room, IReadOnlyList<Zone> zones, string whose)
    {
        Offer(cue, playheadMs, $"Switch or fade {whose}", [.. zones.Select(zone => CueTarget.StrengthOf(zone.Id))], room);
        Kit.Tip("0 is off, 1 is full. A zone set to start off waits for this.");
        Offer(cue, playheadMs, $"Move {whose}", [.. zones.Select(zone => CueTarget.CentreOf(zone.Id))], room);
        Offer(cue, playheadMs, $"Resize {whose}", [.. zones.Select(zone => CueTarget.ExtentOf(zone.Id))], room);

        var setting = zones.SelectMany(zone => EnvironmentChannels.SetBy(zone.Look).Select(channel => CueTarget.OfZone(zone.Id, channel))).ToArray();
        if (setting.Length > 0)
        {
            Offer(cue, playheadMs, $"Whole look of {whose} ({setting.Length} tracks)", setting, room);
            Kit.Tip("A track for each channel the look sets.");
        }

        using var look = ImRaii.Menu($"The look of {whose}");
        if (!look)
        {
            return;
        }

        foreach (var (name, channels) in CueTargetNames.EnvironmentGroups)
        {
            using var group = ImRaii.Menu(name);
            if (!group)
            {
                continue;
            }

            foreach (var channel in channels)
            {
                Offer(cue, playheadMs, CueTargetNames.Of(channel), [.. zones.Select(zone => CueTarget.OfZone(zone.Id, channel))], room);
            }
        }
    }

    private void DrawEffect(Cue cue, int playheadMs, int room, IReadOnlyList<Guid> effects, string whose)
    {
        Offer(cue, playheadMs, $"Tint and fade {whose}", [.. effects.Select(CueTarget.TintOf)], room);
        Kit.Tip("Colour, brighten or fade it, blending between keyframes.");
        Offer(cue, playheadMs, $"Fire {whose}", [.. effects.Select(CueTarget.Firing)], room);
        Kit.Tip("Plays from its start at each keyframe.");
    }

    private void DrawItems(Cue cue, int playheadMs, int room)
    {
        var outline = bench.Outline;
        var lights = outline.Where(item => item.Kind == OutlineKind.Light).ToArray();
        using (var intensity = ImRaii.Menu("Light intensity", lights.Length > 0))
        {
            if (intensity)
            {
                foreach (var light in lights)
                {
                    Offer(cue, playheadMs, $"{light.Label}##{light.Id}", [CueTarget.IntensityOf(light.Id)], room);
                }
            }
        }

        using (var colour = ImRaii.Menu("Light colour", lights.Length > 0))
        {
            if (colour)
            {
                foreach (var light in lights)
                {
                    Offer(cue, playheadMs, $"{light.Label}##{light.Id}", [CueTarget.ColourOf(light.Id)], room);
                }
            }
        }

        var effects = outline.Where(item => item.Kind == OutlineKind.Effect).ToArray();
        using (var tint = ImRaii.Menu("Effect tint", effects.Length > 0))
        {
            if (tint)
            {
                foreach (var effect in effects)
                {
                    Offer(cue, playheadMs, $"{effect.Label}##{effect.Id}", [CueTarget.TintOf(effect.Id)], room);
                }
            }
        }

        using (var fire = ImRaii.Menu("Fire an effect", effects.Length > 0))
        {
            if (fire)
            {
                foreach (var effect in effects)
                {
                    Offer(cue, playheadMs, $"{effect.Label}##{effect.Id}", [CueTarget.Firing(effect.Id)], room);
                }
            }
        }

        var switchable = outline.Where(item => item.Kind == OutlineKind.Furnishing && words.StatesOf(item.Id).CanBeSwitched).ToArray();
        using (var state = ImRaii.Menu("Furnishing state", switchable.Length > 0))
        {
            if (state)
            {
                foreach (var furnishing in switchable)
                {
                    Offer(cue, playheadMs, $"{furnishing.Label}##{furnishing.Id}", [CueTarget.StateOf(furnishing.Id)], room);
                }
            }
        }

        var groups = bench.Scene.Groups();
        using (var grouped = ImRaii.Menu("Show or hide a group", groups.Count > 0))
        {
            if (grouped)
            {
                foreach (var group in groups)
                {
                    Offer(cue, playheadMs, group, [CueTarget.ShowingGroup(group)], room);
                }
            }
        }

        using var single = ImRaii.Menu("Show or hide one item", outline.Count > 0);
        if (!single)
        {
            return;
        }

        foreach (var (kind, name) in new[] { (OutlineKind.Furnishing, "Furnishings"), (OutlineKind.Light, "Lights"), (OutlineKind.Effect, "Effects") })
        {
            var ofKind = outline.Where(item => item.Kind == kind).ToArray();
            using var list = ImRaii.Menu(name, ofKind.Length > 0);
            if (!list)
            {
                continue;
            }

            foreach (var item in ofKind)
            {
                Offer(cue, playheadMs, $"{item.Label}##{item.Id}", [CueTarget.Showing(item.Id)], room);
            }
        }
    }

    // A track starts with one keyframe at the playhead holding the stage's own value, which changes nothing until it is edited.
    // A fire track starts with one shot there.
    private void Offer(Cue cue, int playheadMs, string label, IReadOnlyList<CueTarget> targets, int room)
    {
        var missing = targets.Where(target => cue.TrackFor(target) is null).ToArray();
        if (!ImGui.MenuItem(label, string.Empty, missing.Length == 0 && targets.Count > 0, missing.Length > 0 && missing.Length <= room))
        {
            return;
        }

        var gesture = $"add tracks {++additions}";
        foreach (var target in missing)
        {
            var start = deck.BaseValueOf(target) is { } value ? new[] { new Keyframe(Math.Min(playheadMs, cue.DurationMs), value) } : [];
            deck.PutTrack(cue.Id, new CueTrack(target, [.. start]), gesture);
        }
    }
}
