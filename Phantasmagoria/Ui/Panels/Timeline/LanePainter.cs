using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Timeline;

// What a track does across the stretch of the cue in view, sampled from the cue evaluator.
internal sealed record LaneCurve(int FromMs, int ToMs, CueValue?[] Samples, CueValue? AtTheStart, float Low, float High)
{
    private const float PixelsPerSample = 4f;
    private const int FewestSamples = 24;
    private const int MostSamples = 320;

    public float MsOf(int sample) => FromMs + (float)(ToMs - FromMs) * sample / (Samples.Length - 1);

    public static int SamplesFor(float width) => Math.Clamp((int)(width / PixelsPerSample), FewestSamples, MostSamples);

    // Nothing when the track's target is not on the stage.
    public static LaneCurve? Of(Scene scene, CueTrack track, int fromMs, int toMs, int samples, RealEnvironment real)
    {
        if (TrackPreview.Of(scene, track, real) is not { } preview)
        {
            return null;
        }

        var values = new CueValue?[samples];
        for (var sample = 0; sample < samples; sample++)
        {
            values[sample] = preview.At(fromMs + (int)((long)(toMs - fromMs) * sample / (samples - 1)));
        }

        var atTheStart = preview.At(0);
        var (low, high) = CueTargetNames.RangeOf(track.Target) ?? Spanning(track, atTheStart);
        return new LaneCurve(fromMs, toMs, values, atTheStart, low, high);
    }

    // A number with no span of its own is drawn between the least and the greatest value its track ever takes.
    private static (float Low, float High) Spanning(CueTrack track, CueValue? atTheStart)
    {
        var taken = track.Keyframes.Select(keyframe => keyframe.Value.AsNumber).ToList();
        if (atTheStart is { } start)
        {
            taken.Add(start.AsNumber);
        }

        var (low, high) = taken.Count == 0 ? (0f, 1f) : (taken.Min(), taken.Max());
        return high > low ? (low, high) : (low - 1f, low + 1f);
    }
}

internal static class LanePainter
{
    public static float KeyframeReach => Kit.Scaled(7f);

    private static float DiamondRadius => Kit.Scaled(5.5f);

    public static void Background(ImDrawListPtr canvas, Vector2 corner, Vector2 size, bool striped, TimeScale scale, TimeGrid grid, int durationMs)
    {
        var far = corner + size;
        canvas.AddRectFilled(corner, far, Palette.Packed(striped ? Palette.Faded(Palette.Raised, 0.55f) : Palette.Faded(Palette.Raised, 0.9f)));
        var (first, last) = grid.LinesBetween(scale.MsAt(0f), Math.Min(scale.MsAt(size.X), durationMs));
        for (var line = first; line <= last; line++)
        {
            var x = MathF.Round(corner.X + scale.XOf(grid.At(line)));
            canvas.AddLine(new Vector2(x, corner.Y), new Vector2(x, far.Y), Palette.Packed(Palette.Faded(Palette.Muted, grid.IsStrong(line) ? 0.3f : 0.1f)));
        }

        var end = corner.X + scale.XOf(durationMs);
        if (end < far.X)
        {
            canvas.AddRectFilled(new Vector2(MathF.Max(end, corner.X), corner.Y), far, Palette.Packed(Palette.Faded(Palette.Base, 0.7f)));
        }
    }

    public static void Curve(ImDrawListPtr canvas, Vector2 corner, Vector2 size, TimeScale scale, CueTrack track, LaneCurve curve, int durationMs, Func<CueValue, string> describe)
    {
        if (track.Target.Kind == CueTargetKind.EffectFire)
        {
            Shots(canvas, corner, size, scale, track);
            return;
        }

        switch (track.Target.ValueKind)
        {
            case CueValueKind.Colour:
                Gradient(canvas, corner, size, scale, curve);
                break;
            case CueValueKind.Number:
                Graph(canvas, corner, size, scale, curve);
                break;
            default:
                Blocks(canvas, corner, size, scale, track, curve.AtTheStart, durationMs, describe);
                break;
        }
    }

    public static void Missing(ImDrawListPtr canvas, Vector2 corner, Vector2 size)
    {
        var textTop = corner.Y + (size.Y - ImGui.GetFontSize()) / 2f;
        canvas.AddText(new Vector2(corner.X + Kit.Scaled(8f), textTop), Palette.Packed(Palette.Faded(Palette.Caution, 0.8f)), "Not in this scene: skipped");
    }

    public static void Keyframes(ImDrawListPtr canvas, Vector2 corner, Vector2 size, TimeScale scale, CueTrack track, int? chosenAtMs, int hovered)
    {
        var middle = corner.Y + size.Y / 2f;
        for (var index = 0; index < track.Keyframes.Count; index++)
        {
            var keyframe = track.Keyframes[index];
            var x = corner.X + scale.XOf(keyframe.AtMs);
            if (x < corner.X - DiamondRadius || x > corner.X + size.X + DiamondRadius)
            {
                continue;
            }

            var isChosen = keyframe.AtMs == chosenAtMs;
            var fill = track.Target.ValueKind == CueValueKind.Colour
                ? new Vector4(Vector3.Clamp(keyframe.Value.AsOpaqueColour, Vector3.Zero, Vector3.One), 1f)
                : isChosen ? Palette.Accent : Palette.Text;
            var radius = DiamondRadius * (isChosen || index == hovered ? 1.25f : 1f);
            var (top, right, bottom, left) = (new Vector2(x, middle - radius), new Vector2(x + radius, middle), new Vector2(x, middle + radius), new Vector2(x - radius, middle));
            canvas.AddQuadFilled(top, right, bottom, left, Palette.Packed(fill));
            canvas.AddQuad(top, right, bottom, left, Palette.Packed(isChosen ? Palette.Text : index == hovered ? Palette.Accent : Palette.Base), isChosen ? 2f : 1f);
        }
    }

    private static void Graph(ImDrawListPtr canvas, Vector2 corner, Vector2 size, TimeScale scale, LaneCurve curve)
    {
        var inset = Kit.Scaled(4f);
        var (floor, height) = (corner.Y + size.Y - inset, size.Y - inset * 2f);
        float YOf(CueValue value) => floor - Math.Clamp((value.AsNumber - curve.Low) / (curve.High - curve.Low), 0f, 1f) * height;

        var line = Palette.Packed(Palette.Faded(Palette.Accent, 0.9f));
        var fill = Palette.Packed(Palette.Faded(Palette.Accent, 0.14f));
        for (var sample = 1; sample < curve.Samples.Length; sample++)
        {
            if (curve.Samples[sample - 1] is not { } from || curve.Samples[sample] is not { } to)
            {
                continue;
            }

            var (fromX, toX) = (corner.X + scale.XOf(curve.MsOf(sample - 1)), corner.X + scale.XOf(curve.MsOf(sample)));
            if (toX < corner.X || fromX > corner.X + size.X)
            {
                continue;
            }

            var (start, end) = (new Vector2(fromX, YOf(from)), new Vector2(toX, YOf(to)));
            canvas.AddQuadFilled(start, end, new Vector2(toX, floor), new Vector2(fromX, floor), fill);
            canvas.AddLine(start, end, line, MathF.Max(1.5f, Kit.Scaled(1.5f)));
        }
    }

    private static void Gradient(ImDrawListPtr canvas, Vector2 corner, Vector2 size, TimeScale scale, LaneCurve curve)
    {
        var inset = Kit.Scaled(7f);
        for (var sample = 1; sample < curve.Samples.Length; sample++)
        {
            if (curve.Samples[sample - 1] is not { } from || curve.Samples[sample] is not { } to)
            {
                continue;
            }

            var (fromX, toX) = (corner.X + scale.XOf(curve.MsOf(sample - 1)), corner.X + scale.XOf(curve.MsOf(sample)));
            if (toX < corner.X || fromX > corner.X + size.X)
            {
                continue;
            }

            var (starting, ending) = (Packed(from), Packed(to));
            canvas.AddRectFilledMultiColor(new Vector2(fromX, corner.Y + inset), new Vector2(toX, corner.Y + size.Y - inset), starting, ending, ending, starting);
        }
    }

    // A shot is an instant, so each is a line across the row rather than a block that holds.
    private static void Shots(ImDrawListPtr canvas, Vector2 corner, Vector2 size, TimeScale scale, CueTrack track)
    {
        var line = Palette.Packed(Palette.Faded(Palette.Accent, 0.7f));
        var inset = Kit.Scaled(3f);
        foreach (var keyframe in track.Keyframes)
        {
            var x = MathF.Round(corner.X + scale.XOf(keyframe.AtMs));
            if (x >= corner.X && x <= corner.X + size.X)
            {
                canvas.AddLine(new Vector2(x, corner.Y + inset), new Vector2(x, corner.Y + size.Y - inset), line, MathF.Max(2f, Kit.Scaled(2f)));
            }
        }
    }

    // Skies, weathers, textures, visibility and a furnishing's state change at the keyframe, so each holds as a block until the next.
    private static void Blocks(ImDrawListPtr canvas, Vector2 corner, Vector2 size, TimeScale scale, CueTrack track, CueValue? atTheStart, int durationMs, Func<CueValue, string> describe)
    {
        var inset = Kit.Scaled(6f);
        var isVisibility = track.Target.ValueKind == CueValueKind.Shown;
        var end = corner.X + MathF.Min(scale.XOf(durationMs), size.X);
        var textTop = corner.Y + (size.Y - ImGui.GetFontSize()) / 2f;
        for (var index = -1; index < track.Keyframes.Count; index++)
        {
            var value = index < 0 ? atTheStart : track.Keyframes[index].Value;
            var from = corner.X + (index < 0 ? scale.XOf(0) : scale.XOf(track.Keyframes[index].AtMs));
            var to = index + 1 < track.Keyframes.Count ? corner.X + scale.XOf(track.Keyframes[index + 1].AtMs) : end;
            if (value is not { } held || to <= from || to < corner.X || from > corner.X + size.X || (index < 0 && !isVisibility))
            {
                continue;
            }

            var (near, far) = (new Vector2(from, corner.Y + inset), new Vector2(to - 1f, corner.Y + size.Y - inset));
            var tint = isVisibility ? Palette.Good : Palette.Accent;
            if (!isVisibility || held.IsShown)
            {
                canvas.AddRectFilled(near, far, Palette.Packed(Palette.Faded(tint, 0.2f)), Kit.Scaled(3f));
            }

            canvas.AddRect(near, far, Palette.Packed(Palette.Faded(isVisibility && !held.IsShown ? Palette.Muted : tint, 0.6f)), Kit.Scaled(3f));
            canvas.PushClipRect(Vector2.Max(near, corner), Vector2.Min(far, corner + size), true);
            canvas.AddText(new Vector2(from + DiamondRadius * 2f, textTop), Palette.Packed(Palette.Muted), describe(held));
            canvas.PopClipRect();
        }
    }

    private static uint Packed(CueValue colour) => Palette.Packed(new Vector4(Vector3.Clamp(colour.AsOpaqueColour, Vector3.Zero, Vector3.One), 1f));
}
