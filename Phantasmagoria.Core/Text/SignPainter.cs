using System.Numerics;
using System.Text;

namespace Phantasmagoria.Core.Text;

// A sign drawn as a picture: the letters sampled up from the game's font, then outline, shadow, glow and backing worked
// out from how far each pixel lies from the letters. LetterHeight is how many pixels one letter height spans.
public sealed record PaintedSign(byte[] Rgba, int Width, int Height, float LetterHeight)
{
    // At a scale of one a letter stands this tall, in yalms.
    public const float LetterYalms = 0.4f;

    public Vector2 Yalms => new Vector2(Width, Height) / LetterHeight * LetterYalms;
}

public static class SignPainter
{
    private const float WantedLetterPixels = 96f;
    private const int LargestSide = 2048;
    private const float Slant = 0.2f;
    private const float BoldGrowth = 0.035f;
    private const float BackingMargin = 0.3f;
    private const float BackingCorner = 0.25f;
    private const float ShadowSoftness = 0.03f;
    private const float Breathing = 0.06f;

    private sealed record Placed(GameFont.Glyph Glyph, float X, float Top, float Baseline);

    // The letters alone, laid out exactly as on the whole sign, make the panel that lights itself in front of it.
    public static PaintedSign? Paint(TextSign sign, GameFont font, bool lettersOnly = false)
    {
        var lines = sign.Words.Split('\n');
        var lineStep = font.LineHeight * sign.LineSpacing;
        var spacing = sign.LetterSpacing * font.Size;
        var laidOut = lines.Select(line => LayOut(line, font, spacing)).ToArray();
        var blockWidth = Math.Max(1f, laidOut.Max(line => line.Width)) + (sign.Italic ? Slant * font.LineHeight : 0f);
        var blockHeight = font.LineHeight + (lineStep * (lines.Length - 1));

        var reach = Math.Max(sign.Outline + (sign.Shadow * 1.5f), sign.Outline + sign.Glow) + (TextSign.IsOn(sign.BackingColour) ? BackingMargin : 0f) + Breathing;
        var scale = WantedLetterPixels / font.Size;
        var padding = reach * font.Size;
        scale = Math.Min(scale, (LargestSide - 2) / ((Math.Max(blockWidth, blockHeight) + (2 * padding)) * 1f));
        var letter = font.Size * scale;
        var pad = padding * scale;
        var (width, height) = ((int)MathF.Ceiling((blockWidth * scale) + (2 * pad)), (int)MathF.Ceiling((blockHeight * scale) + (2 * pad)));
        if (width < 1 || height < 1)
        {
            return null;
        }

        var placed = new List<Placed>();
        for (var index = 0; index < lines.Length; index++)
        {
            var (glyphs, lineWidth) = laidOut[index];
            var shift = sign.Align switch
            {
                TextAlign.Left => 0f,
                TextAlign.Right => blockWidth - lineWidth,
                _ => (blockWidth - lineWidth) / 2f,
            };
            var top = index * lineStep;
            placed.AddRange(glyphs.Select(glyph => glyph with { X = glyph.X + shift, Top = top + glyph.Top, Baseline = top + font.Ascent }));
        }

        var coverage = Letters(placed, font, width, height, scale, pad, sign.Italic);
        var outside = DistanceFrom(coverage, width, height);
        if (sign.Bold)
        {
            Grow(coverage, outside, BoldGrowth * letter);
            outside = DistanceFrom(coverage, width, height);
        }

        var outline = !lettersOnly && sign.Outline > 0f && TextSign.IsOn(sign.OutlineColour) ? Grown(coverage, outside, sign.Outline * letter) : null;
        var body = outline ?? coverage;
        var canvas = new Vector4[width * height];
        var textTop = pad;
        var textBottom = pad + (blockHeight * scale);

        float[]? backing = null;
        if (!lettersOnly && TextSign.IsOn(sign.BackingColour))
        {
            var margin = BackingMargin * letter;
            Layer(canvas, backing = Backing(width, height, pad - margin, textTop - margin, width - pad + margin, textBottom + margin, BackingCorner * letter), _ => sign.BackingColour);
        }

        if (!lettersOnly && sign.Glow > 0f && TextSign.IsOn(sign.GlowColour))
        {
            var spread = sign.Glow * letter;
            var edge = sign.Outline * letter;
            var glow = new float[width * height];
            for (var at = 0; at < glow.Length; at++)
            {
                var beyond = Math.Max(0f, outside[at] - edge) / spread;
                glow[at] = beyond >= 1f ? 0f : (1f - beyond) * (1f - beyond);
            }

            Layer(canvas, glow, _ => sign.GlowColour);
        }

        if (!lettersOnly && sign.Shadow > 0f && TextSign.IsOn(sign.ShadowColour))
        {
            var offset = (int)MathF.Round(sign.Shadow * letter);
            Layer(canvas, Blurred(Shifted(body, width, height, offset), width, height, Math.Max(1, (int)(ShadowSoftness * letter))), _ => sign.ShadowColour);
        }

        if (outline is not null)
        {
            Layer(canvas, outline, _ => sign.OutlineColour);
        }

        var fades = TextSign.IsOn(sign.FadeTo) && sign.FadeTo != sign.Colour;
        Layer(canvas, coverage, at => fades ? Mix(sign.Colour, sign.FadeTo, Math.Clamp(((at / width) - textTop) / Math.Max(1f, textBottom - textTop), 0f, 1f)) : sign.Colour);
        var outermost = new[] { (TextSign.IsOn(sign.BackingColour), sign.BackingColour), (sign.Glow > 0f && TextSign.IsOn(sign.GlowColour), sign.GlowColour), (outline is not null, sign.OutlineColour) }
            .FirstOrDefault(layer => layer.Item1, (true, sign.Colour)).Item2;
        Dither(canvas, width, body, backing);
        return new PaintedSign(Straight(canvas, outermost), width, height, letter);
    }

    // The game draws a panel's pixels wholly or not at all, cutting at half. A glow or shadow fading out would end in a
    // hard line, so where only they lie it is scattered instead: the share of pixels drawn follows how much shows.
    private static void Dither(Vector4[] canvas, int width, float[] body, float[]? backing)
    {
        ReadOnlySpan<byte> order = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];
        for (var at = 0; at < canvas.Length; at++)
        {
            var alpha = canvas[at].W;
            if (alpha is <= 0f or >= 1f || body[at] >= 0.5f || (backing is not null && backing[at] >= 0.5f))
            {
                continue;
            }

            var threshold = (order[((at / width) % 4 * 4) + (at % width % 4)] + 0.5f) / 16f;
            canvas[at] = alpha > threshold ? canvas[at] / alpha : Vector4.Zero;
        }
    }

    private static (List<Placed> Glyphs, float Width) LayOut(string line, GameFont font, float spacing)
    {
        var glyphs = new List<Placed>();
        var pen = 0f;
        var previous = -1;
        foreach (var rune in line.EnumerateRunes())
        {
            var letter = rune.Value;
            var glyph = font.GlyphOf(letter) ?? font.GlyphOf('?');
            if (glyph is null)
            {
                continue;
            }

            if (previous >= 0)
            {
                pen += font.KerningOf(previous, letter) + spacing;
            }

            glyphs.Add(new Placed(glyph, pen, glyph.Top, 0f));
            pen += glyph.Advance;
            previous = letter;
        }

        return (glyphs, Math.Max(0f, pen));
    }

    // Each letter sampled up from its four-bit coverage, smoothly, and slanted about its baseline when italic.
    private static float[] Letters(List<Placed> placed, GameFont font, int width, int height, float scale, float pad, bool italic)
    {
        var coverage = new float[width * height];
        foreach (var (glyph, x, top, baseline) in placed)
        {
            var left = pad + (x * scale);
            var upper = pad + (top * scale);
            var lean = italic ? Slant * (baseline - top) * scale : 0f;
            var fromX = (int)MathF.Floor(left - 1);
            var toX = (int)MathF.Ceiling(left + (glyph.Width * scale) + lean + 1);
            var fromY = (int)MathF.Floor(upper - 1);
            var toY = (int)MathF.Ceiling(upper + (glyph.Height * scale) + 1);
            for (var py = Math.Max(0, fromY); py < Math.Min(height, toY); py++)
            {
                var v = ((py + 0.5f - upper) / scale) - 0.5f;
                var leaning = italic ? Slant * ((baseline * scale) + pad - py) : 0f;
                for (var px = Math.Max(0, fromX); px < Math.Min(width, toX); px++)
                {
                    var u = ((px + 0.5f - left - leaning) / scale) - 0.5f;
                    var sample = Sampled(font, glyph, u, v);
                    ref var at = ref coverage[(py * width) + px];
                    at = Math.Max(at, sample);
                }
            }
        }

        return coverage;
    }

    private static float Sampled(GameFont font, GameFont.Glyph glyph, float u, float v)
    {
        var (x, y) = ((int)MathF.Floor(u), (int)MathF.Floor(v));
        var (fx, fy) = (u - x, v - y);
        var top = Lerp(font.CoverageOf(glyph, x, y), font.CoverageOf(glyph, x + 1, y), fx);
        var bottom = Lerp(font.CoverageOf(glyph, x, y + 1), font.CoverageOf(glyph, x + 1, y + 1), fx);
        return Lerp(top, bottom, fy);
    }

    // How far each pixel lies from the nearest one at least half covered, in pixels. None for those covered.
    public static float[] DistanceFrom(float[] coverage, int width, int height)
    {
        // Far enough that no real distance reaches it, and small enough that sums of whole squares stay exact.
        const float Far = 1e7f;
        var squared = new float[width * height];
        for (var at = 0; at < squared.Length; at++)
        {
            squared[at] = coverage[at] >= 0.5f ? 0f : Far;
        }

        var line = new float[Math.Max(width, height)];
        var result = new float[line.Length];
        var hulls = new int[line.Length];
        var bounds = new float[line.Length + 1];
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                line[y] = squared[(y * width) + x];
            }

            Transform(line, height, result, hulls, bounds);
            for (var y = 0; y < height; y++)
            {
                squared[(y * width) + x] = result[y];
            }
        }

        for (var y = 0; y < height; y++)
        {
            Array.Copy(squared, y * width, line, 0, width);
            Transform(line, width, result, hulls, bounds);
            Array.Copy(result, 0, squared, y * width, width);
        }

        for (var at = 0; at < squared.Length; at++)
        {
            squared[at] = MathF.Sqrt(squared[at]);
        }

        return squared;
    }

    // The lower envelope of parabolas, one per sample: exact squared distances along a line in one pass.
    private static void Transform(float[] values, int count, float[] result, int[] hulls, float[] bounds)
    {
        var hull = 0;
        hulls[0] = 0;
        bounds[0] = float.NegativeInfinity;
        bounds[1] = float.PositiveInfinity;
        for (var q = 1; q < count; q++)
        {
            var crossing = Crossing(values, q, hulls[hull]);
            while (crossing <= bounds[hull])
            {
                hull--;
                crossing = Crossing(values, q, hulls[hull]);
            }

            hull++;
            hulls[hull] = q;
            bounds[hull] = crossing;
            bounds[hull + 1] = float.PositiveInfinity;
        }

        hull = 0;
        for (var q = 0; q < count; q++)
        {
            while (bounds[hull + 1] < q)
            {
                hull++;
            }

            var p = hulls[hull];
            result[q] = ((q - p) * (q - p)) + values[p];
        }
    }

    private static float Crossing(float[] values, int q, int p) => ((values[q] + (q * q)) - (values[p] + (p * p))) / (2f * (q - p));

    private static float[] Grown(float[] coverage, float[] outside, float by)
    {
        var grown = (float[])coverage.Clone();
        Grow(grown, outside, by);
        return grown;
    }

    private static void Grow(float[] coverage, float[] outside, float by)
    {
        for (var at = 0; at < coverage.Length; at++)
        {
            coverage[at] = Math.Max(coverage[at], Math.Clamp(by + 0.5f - outside[at], 0f, 1f));
        }
    }

    private static float[] Shifted(float[] mask, int width, int height, int by)
    {
        var shifted = new float[mask.Length];
        for (var y = by; y < height; y++)
        {
            for (var x = by; x < width; x++)
            {
                shifted[(y * width) + x] = mask[((y - by) * width) + x - by];
            }
        }

        return shifted;
    }

    // Two box passes each way: close enough to a soft blur for a shadow's edge.
    private static float[] Blurred(float[] mask, int width, int height, int radius)
    {
        var current = mask;
        for (var pass = 0; pass < 2; pass++)
        {
            current = Box(current, width, height, radius, 1, width);
            current = Box(current, height, width, radius, width, 1);
        }

        return current;
    }

    private static float[] Box(float[] source, int length, int lines, int radius, int step, int lineStep)
    {
        var result = new float[source.Length];
        for (var line = 0; line < lines; line++)
        {
            var start = line * lineStep;
            var sum = 0f;
            for (var i = -radius; i <= radius; i++)
            {
                sum += i >= 0 && i < length ? source[start + (i * step)] : 0f;
            }

            for (var i = 0; i < length; i++)
            {
                result[start + (i * step)] = sum / ((2 * radius) + 1);
                var leaving = i - radius;
                var entering = i + radius + 1;
                sum += (entering < length ? source[start + (entering * step)] : 0f) - (leaving >= 0 ? source[start + (leaving * step)] : 0f);
            }
        }

        return result;
    }

    private static float[] Backing(int width, int height, float left, float top, float right, float bottom, float corner)
    {
        var mask = new float[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var dx = Math.Max(Math.Max(left + corner - (x + 0.5f), (x + 0.5f) - (right - corner)), 0f);
                var dy = Math.Max(Math.Max(top + corner - (y + 0.5f), (y + 0.5f) - (bottom - corner)), 0f);
                mask[(y * width) + x] = Math.Clamp(corner + 0.5f - MathF.Sqrt((dx * dx) + (dy * dy)), 0f, 1f);
            }
        }

        return mask;
    }

    // Laid over what is beneath, premultiplied.
    private static void Layer(Vector4[] canvas, float[] mask, Func<int, uint> colourAt)
    {
        for (var at = 0; at < canvas.Length; at++)
        {
            if (mask[at] <= 0f)
            {
                continue;
            }

            var colour = colourAt(at);
            var alpha = mask[at] * (colour & 0xFF) / 255f;
            var over = new Vector4(((colour >> 24) & 0xFF) / 255f * alpha, ((colour >> 16) & 0xFF) / 255f * alpha, ((colour >> 8) & 0xFF) / 255f * alpha, alpha);
            canvas[at] = over + (canvas[at] * (1f - alpha));
        }
    }

    // Clear pixels take the outermost layer's colour, so the smaller copies of the picture the game draws far away
    // fade the edges out rather than darkening them.
    private static byte[] Straight(Vector4[] canvas, uint clear)
    {
        var bleed = new Vector3((clear >> 24) & 0xFF, (clear >> 16) & 0xFF, (clear >> 8) & 0xFF) / 255f;
        var rgba = new byte[canvas.Length * 4];
        for (var at = 0; at < canvas.Length; at++)
        {
            var pixel = canvas[at];
            var colour = pixel.W > 0f ? new Vector3(pixel.X, pixel.Y, pixel.Z) / pixel.W : bleed;
            rgba[at * 4] = Byte(colour.X);
            rgba[(at * 4) + 1] = Byte(colour.Y);
            rgba[(at * 4) + 2] = Byte(colour.Z);
            rgba[(at * 4) + 3] = Byte(pixel.W);
        }

        return rgba;
    }

    private static uint Mix(uint from, uint to, float t)
    {
        uint Channel(int shift) => (uint)Math.Round(Lerp((from >> shift) & 0xFF, (to >> shift) & 0xFF, t)) << shift;
        return Channel(24) | Channel(16) | Channel(8) | Channel(0);
    }

    private static float Lerp(float from, float to, float t) => from + ((to - from) * t);

    private static byte Byte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
}
