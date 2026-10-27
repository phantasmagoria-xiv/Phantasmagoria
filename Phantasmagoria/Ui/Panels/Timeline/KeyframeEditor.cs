using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Timeline;

// The chosen keyframe: when it falls, the value it brings, and how that value is approached.
internal sealed class KeyframeEditor(Workbench bench, CueDeck deck, CueWords words, SkyCatalogue skies, WeatherCatalogue weathers)
{
    private const float SecondsPerHour = 3600f;
    private static readonly Easing[] Easings = Enum.GetValues<Easing>();

    // Gives where the keyframe now is, or nothing once it has been deleted. The serial names the undo step, one per choosing.
    public int? Draw(Cue cue, CueTrack track, Keyframe keyframe, int serial)
    {
        var target = track.Target;
        Kit.Icon(CueWords.IconOf(target), Palette.Accent);
        ImGui.SameLine();
        ImGui.TextWrapped(words.NameOf(target));

        var at = keyframe.AtMs;
        using (ImRaii.Disabled(!deck.CanEdit))
        using (var grid = new PropertyGrid("keyframe"))
        {
            if (grid.Shown)
            {
                at = DrawTime(cue, track, keyframe, serial);
                var value = DrawValue(target, keyframe.Value);
                var easing = DrawEasing(target, keyframe.Easing);
                if (value != keyframe.Value || easing != keyframe.Easing)
                {
                    deck.PutKeyframe(cue.Id, target, new Keyframe(at, value, easing), $"keyframe value {serial}");
                }
            }
        }

        if (Kit.IconTextButton(FontAwesomeIcon.Trash, "Delete keyframe", "Delete", deck.WhyNotEdit, Palette.Bad))
        {
            deck.RemoveKeyframe(cue.Id, target, at);
            return null;
        }

        return at;
    }

    private int DrawTime(Cue cue, CueTrack track, Keyframe keyframe, int serial)
    {
        var seconds = keyframe.AtMs / 1000f;
        PropertyGrid.Row("At", "Or drag it along its row.");
        if (!ImGui.DragFloat("##at", ref seconds, 0.01f, 0f, cue.DurationMs / 1000f, "%.2f s"))
        {
            return keyframe.AtMs;
        }

        var others = track.Keyframes.Where(other => other.AtMs != keyframe.AtMs).Select(other => other.AtMs).ToArray();
        return KeyframeHits.Landing(seconds * 1000d, cue.DurationMs, null, others) is { } to
            && deck.MoveKeyframe(cue.Id, track.Target, keyframe.AtMs, to, $"keyframe time {serial}")
                ? to
                : keyframe.AtMs;
    }

    private CueValue DrawValue(CueTarget target, CueValue value)
    {
        switch (target.ValueKind)
        {
            case CueValueKind.Colour:
                return target.Kind == CueTargetKind.EffectTint ? DrawTint(value) : DrawColour(target, value);
            case CueValueKind.Shown:
                return target.Kind == CueTargetKind.EffectFire ? DrawShot(value) : DrawShown(value);
            case CueValueKind.Choice:
                return DrawChoice(target, value);
            case CueValueKind.State:
                return DrawState(target, value);
            case CueValueKind.Point:
                return target.Kind == CueTargetKind.ZoneExtent ? DrawExtent(target, value) : DrawPlace(value);
            default:
                return DrawNumber(target, value);
        }
    }

    private static CueValue DrawNumber(CueTarget target, CueValue value)
    {
        var number = value.AsNumber;
        if (target.Kind == CueTargetKind.ZoneStrength)
        {
            PropertyGrid.Row("Strength", "0 is off, 1 is full. Step easing switches instead of fading.");
        }
        else
        {
            PropertyGrid.Row("Value");
        }

        if (target.Channel == EnvironmentChannel.DayTime)
        {
            var hour = number / SecondsPerHour;
            if (ImGui.SliderFloat("##value", ref hour, 0f, 24f, StageTitle.ClockOf(number)))
            {
                number = Math.Clamp(hour * SecondsPerHour, 0f, MathF.BitDecrement(TimeOfDay.SecondsPerDay));
            }
        }
        else if (target.Channel == EnvironmentChannel.WindDirection)
        {
            ImGui.SliderAngle("##value", ref number, -180f, 180f);
        }
        else if (CueTargetNames.RangeOf(target) is { } range)
        {
            ImGui.SliderFloat("##value", ref number, range.Low, range.High, target.Kind == CueTargetKind.LightIntensity ? "%.1f" : "%.2f");
        }
        else
        {
            ImGui.DragFloat("##value", ref number, 0.01f);
        }

        return float.IsFinite(number) && number != value.AsNumber ? CueValue.Number(number) : value;
    }

    private CueValue DrawPlace(CueValue value)
    {
        var place = value.AsPoint;
        PropertyGrid.Row("Middle", "Glides here from the keyframe before.");
        ImGui.DragFloat3("##value", ref place, 0.05f, -ZoneLimits.FarthestCoordinate, ZoneLimits.FarthestCoordinate, "%.2f");
        PropertyGrid.Row(string.Empty);
        if (Kit.IconTextButton(FontAwesomeIcon.Male, "Where you stand", "Move the middle to your feet.", bench.PlayerPosition is null ? "Can't see where you are." : null)
            && bench.PlayerPosition is { } feet)
        {
            place = feet;
        }

        return IsFinite(place) && place != value.AsPoint ? CueValue.Point(place) : value;
    }

    // A sphere has one radius. A box is sized by its width, height and depth, as in the zone's own editor.
    private CueValue DrawExtent(CueTarget target, CueValue value)
    {
        var extent = value.AsPoint;
        if (bench.Scene.ZoneWith(target.Item) is not { Shape: ZoneShape.Box })
        {
            var radius = extent.X;
            PropertyGrid.Row("Radius", "In yalms.");
            if (ImGui.DragFloat("##value", ref radius, 0.05f, ZoneLimits.SmallestExtent, ZoneLimits.LargestExtent, "%.2f"))
            {
                extent = new Vector3(radius);
            }
        }
        else
        {
            var size = extent * 2f;
            PropertyGrid.Row("Size", "Width, height and depth, in yalms.");
            if (ImGui.DragFloat3("##value", ref size, 0.1f, ZoneLimits.SmallestExtent * 2f, ZoneLimits.LargestExtent * 2f, "%.2f"))
            {
                extent = size / 2f;
            }
        }

        return IsFinite(extent) && extent != value.AsPoint ? CueValue.Point(extent) : value;
    }

    private static bool IsFinite(Vector3 point) => float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);

    private static CueValue DrawColour(CueTarget target, CueValue value)
    {
        PropertyGrid.Row("Colour");
        if (target.Kind == CueTargetKind.LightColour || EnvironmentChannels.HasNoAlpha(target.Channel))
        {
            var opaque = value.AsOpaqueColour;
            var isLight = target.Channel is EnvironmentChannel.Sunlight or EnvironmentChannel.Moonlight;
            ImGui.ColorEdit3("##value", ref opaque, isLight ? ImGuiColorEditFlags.Hdr | ImGuiColorEditFlags.Float : ImGuiColorEditFlags.None);
            return opaque != value.AsOpaqueColour ? CueValue.Colour(opaque) : value;
        }

        var colour = value.Amount;
        ImGui.ColorEdit4("##value", ref colour);
        return colour != value.Amount ? CueValue.Colour(colour) : value;
    }

    // A tint multiplies the effect's own colours: white leaves them be, and above 1 brightens them, up to twice over.
    private static CueValue DrawTint(CueValue value)
    {
        var tint = value.AsOpaqueColour;
        var opacity = value.Amount.W;
        var brightest = MathF.Max(tint.X, MathF.Max(tint.Y, tint.Z));
        var hue = brightest > 1f ? tint / brightest : tint;
        PropertyGrid.Row("Colour", "Multiplies the effect's colours. White leaves them as they are.");
        if (ImGui.ColorEdit3("##value", ref hue, ImGuiColorEditFlags.Float))
        {
            tint = brightest > 1f ? hue * brightest : hue;
        }

        var brightness = MathF.Max(brightest, 1f);
        PropertyGrid.Row("Brighter", "Up to twice as bright at 2.");
        if (ImGui.SliderFloat("##brighter", ref brightness, 1f, EffectLook.BrightestTint, "%.2f"))
        {
            var top = MathF.Max(hue.X, MathF.Max(hue.Y, hue.Z));
            tint = top > 0f ? hue / top * brightness : new Vector3(brightness);
        }

        PropertyGrid.Row("Opacity", null);
        ImGui.SliderFloat("##opacity", ref opacity, 0f, 1f, "%.2f");

        var colour = Vector4.Clamp(new Vector4(tint, opacity), Vector4.Zero, new Vector4(EffectLook.BrightestTint, EffectLook.BrightestTint, EffectLook.BrightestTint, 1f));
        return colour != value.Amount && float.IsFinite(colour.X + colour.Y + colour.Z + colour.W) ? CueValue.Colour(colour) : value;
    }

    private static CueValue DrawShot(CueValue value)
    {
        PropertyGrid.Row("Here");
        ImGui.AlignTextToFramePadding();
        Kit.Muted("Plays from its start");
        Kit.Tip("Each keyframe on a fire row is one shot.");
        return value.IsShown ? value : CueValue.Shown(true);
    }

    private static CueValue DrawShown(CueValue value)
    {
        var shown = value.IsShown;
        PropertyGrid.Row("From here", "Until the next keyframe.");
        if (ImGui.RadioButton("Shown", shown))
        {
            shown = true;
        }

        ImGui.SameLine();
        if (ImGui.RadioButton("Hidden", !shown))
        {
            shown = false;
        }

        return shown != value.IsShown ? CueValue.Shown(shown) : value;
    }

    private CueValue DrawState(CueTarget target, CueValue value)
    {
        var states = words.StatesOf(target.Item);
        var chosen = value.AsState;
        PropertyGrid.Row("State", "Holds until the next keyframe or the cue stops.");
        using var combo = ImRaii.Combo("##value", states.NameOf(chosen));
        if (combo)
        {
            foreach (var state in states.All)
            {
                if (ImGui.Selectable($"{states.NameOf(state.Index)}##{state.Index}", state.Index == chosen))
                {
                    chosen = state.Index;
                }
            }
        }

        return chosen != value.AsState ? CueValue.InState(chosen) : value;
    }

    private CueValue DrawChoice(CueTarget target, CueValue value)
    {
        var chosen = value.Choice;
        switch (target.Channel)
        {
            case EnvironmentChannel.SkyTexture:
                PropertyGrid.Row("Sky", $"The game has {skies.SkyIds.Count} skies.");
                using (var combo = ImRaii.Combo("##value", $"Sky {chosen}"))
                {
                    if (combo)
                    {
                        foreach (var sky in skies.SkyIds)
                        {
                            if (ImGui.Selectable($"Sky {sky}", sky == chosen))
                            {
                                chosen = sky;
                            }
                        }
                    }
                }

                break;

            case EnvironmentChannel.Weather:
                PropertyGrid.Row("Weather", "This zone's weathers.");
                using (var combo = ImRaii.Combo("##value", words.WeatherNamed(chosen)))
                {
                    if (combo)
                    {
                        foreach (var weather in weathers.InThisZone())
                        {
                            if (ImGui.Selectable($"{weather.Name}##{weather.Id}", weather.Id == chosen))
                            {
                                chosen = weather.Id;
                            }
                        }
                    }
                }

                break;

            default:
                var number = (int)Math.Min(chosen, int.MaxValue);
                PropertyGrid.Row("Texture", "Game texture number.");
                if (ImGui.DragInt("##value", ref number, 0.1f, 0, int.MaxValue))
                {
                    chosen = (uint)Math.Max(number, 0);
                }

                break;
        }

        return chosen != value.Choice ? CueValue.Chosen(chosen) : value;
    }

    private static Easing DrawEasing(CueTarget target, Easing easing)
    {
        if (target.Kind == CueTargetKind.EffectFire)
        {
            return easing;
        }

        if (target.Switches)
        {
            PropertyGrid.Row("Change");
            ImGui.AlignTextToFramePadding();
            Kit.Muted("Changes at the keyframe");
            Kit.Tip("Skies, weathers, textures, visibility and states don't blend.");
            return easing;
        }

        PropertyGrid.Row("Easing", "How the value moves here from the keyframe before.");
        using var combo = ImRaii.Combo("##easing", CueTargetNames.Of(easing));
        if (!combo)
        {
            return easing;
        }

        foreach (var candidate in Easings)
        {
            if (ImGui.Selectable(CueTargetNames.Of(candidate), candidate == easing))
            {
                easing = candidate;
            }
        }

        return easing;
    }
}
