using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Timeline;

// The chosen keyframe: when it falls, the value it brings, and how that value is approached.
internal sealed class KeyframeEditor(CueDeck deck, CueWords words, SkyCatalogue skies, WeatherCatalogue weathers)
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
                return DrawColour(target, value);
            case CueValueKind.Shown:
                return DrawShown(value);
            case CueValueKind.Choice:
                return DrawChoice(target, value);
            case CueValueKind.State:
                return DrawState(target, value);
            default:
                return DrawNumber(target, value);
        }
    }

    private static CueValue DrawNumber(CueTarget target, CueValue value)
    {
        var number = value.AsNumber;
        PropertyGrid.Row("Value");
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
        PropertyGrid.Row("State", "The state the furnishing is switched to at this keyframe. It stays in it until the next keyframe, or until the cue is stopped.");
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
                PropertyGrid.Row("Sky", $"{skies.SkyIds.Count} skies are in the game.");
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
        if (target.Switches)
        {
            PropertyGrid.Row("Change");
            ImGui.AlignTextToFramePadding();
            Kit.Muted("Changes at the keyframe");
            Kit.Tip("Skies, weathers, textures, visibility and a furnishing's state do not blend. They change when the keyframe is reached.");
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
