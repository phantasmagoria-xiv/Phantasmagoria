using System.Numerics;

namespace Phantasmagoria.Core.Assets;

// A small still of a model for the studio's tiles: its first shape seen from the front, a little above and to the
// side, painted with its picture or plain, lit from over the viewer's shoulder, on a clear ground,
// with its picture's clear parts cut out as the game does.
public static class ModelPortrait
{
    private const float Turn = -35f * MathF.PI / 180f;
    private const float Tilt = 25f * MathF.PI / 180f;
    private const float Margin = 0.9f;
    private static readonly Vector3 Light = Vector3.Normalize(new Vector3(-0.4f, 0.8f, 0.6f));

    public sealed record Paint(byte[] Rgba, int Width, int Height)
    {
        public Vector4 At(Vector2 uv)
        {
            var x = (int)(Wrapped(uv.X) * Width) % Width;
            var y = (int)(Wrapped(uv.Y) * Height) % Height;
            var at = ((y * Width) + x) * 4;
            return new Vector4(Rgba[at], Rgba[at + 1], Rgba[at + 2], Rgba[at + 3]) / 255f;
        }

        private static float Wrapped(float value) => value - MathF.Floor(value);
    }

    public static byte[] Drawn(ModelShape shape, int side, Paint? paint = null)
    {
        var view = Matrix4x4.CreateRotationY(Turn) * Matrix4x4.CreateRotationX(Tilt);
        var frame = shape.Frames[0];
        var seen = frame.Positions.Select(position => Vector3.Transform(position, view)).ToArray();
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var point in seen)
        {
            (min, max) = (Vector3.Min(min, point), Vector3.Max(max, point));
        }

        var centre = (min + max) / 2f;
        var scale = side * Margin / MathF.Max(1e-4f, MathF.Max(max.X - min.X, max.Y - min.Y));
        var onScreen = seen.Select(point => new Vector3(((point.X - centre.X) * scale) + (side / 2f), (side / 2f) - ((point.Y - centre.Y) * scale), point.Z)).ToArray();

        var rgba = new byte[side * side * 4];
        var depth = new float[side * side];
        Array.Fill(depth, float.MinValue);
        for (var index = 0; index + 2 < shape.Indices.Length; index += 3)
        {
            var (a, b, c) = (shape.Indices[index], shape.Indices[index + 1], shape.Indices[index + 2]);
            Fill(rgba, depth, side, (onScreen[a], onScreen[b], onScreen[c]), vertex =>
            {
                var corner = vertex switch { 0 => a, 1 => b, _ => c };
                return (Vector3.TransformNormal(frame.Normals[corner], view), shape.Uvs[corner]);
            }, paint);
        }

        return rgba;
    }

    private static void Fill(byte[] rgba, float[] depth, int side, (Vector3 A, Vector3 B, Vector3 C) corners, Func<int, (Vector3 Normal, Vector2 Uv)> of, Paint? paint)
    {
        var (a, b, c) = corners;
        var area = Edge(a, b, c);
        if (MathF.Abs(area) < 1e-6f)
        {
            return;
        }

        var (left, right) = ((int)MathF.Max(0, MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)))), (int)MathF.Min(side - 1, MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X)))));
        var (top, bottom) = ((int)MathF.Max(0, MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)))), (int)MathF.Min(side - 1, MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)))));
        var (first, second, third) = (of(0), of(1), of(2));
        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                var point = new Vector3(x + 0.5f, y + 0.5f, 0f);
                var (wa, wb, wc) = (Edge(b, c, point) / area, Edge(c, a, point) / area, Edge(a, b, point) / area);
                if (wa < 0 || wb < 0 || wc < 0)
                {
                    continue;
                }

                var z = (wa * a.Z) + (wb * b.Z) + (wc * c.Z);
                var at = (y * side) + x;
                var painted = paint?.At((wa * first.Uv) + (wb * second.Uv) + (wc * third.Uv)) ?? new Vector4(0.85f, 0.85f, 0.85f, 1f);
                if (z <= depth[at] || painted.W < 0.5f)
                {
                    continue;
                }

                depth[at] = z;
                var normal = Vector3.Normalize((wa * first.Normal) + (wb * second.Normal) + (wc * third.Normal));
                var facing = !float.IsFinite(normal.X) ? Vector3.UnitZ : normal.Z < 0 ? -normal : normal;
                var colour = new Vector3(painted.X, painted.Y, painted.Z);
                var lit = colour * (0.35f + (0.65f * MathF.Max(0f, Vector3.Dot(facing, Light))));
                rgba[at * 4] = (byte)(Math.Clamp(lit.X, 0f, 1f) * 255);
                rgba[(at * 4) + 1] = (byte)(Math.Clamp(lit.Y, 0f, 1f) * 255);
                rgba[(at * 4) + 2] = (byte)(Math.Clamp(lit.Z, 0f, 1f) * 255);
                rgba[(at * 4) + 3] = 255;
            }
        }
    }

    private static float Edge(Vector3 from, Vector3 to, Vector3 point) => ((to.X - from.X) * (point.Y - from.Y)) - ((to.Y - from.Y) * (point.X - from.X));
}
