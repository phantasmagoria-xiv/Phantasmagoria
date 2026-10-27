using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Phantasmagoria.Core.Effects;

// Redraws a game effect in one colour. A tint only multiplies, and a red effect times blue is black. So here each
// particle's own colour becomes the chosen colour at that colour's brightness, and every other colour that multiplies
// with it (emitters, per-type colours, simple colours and the textures the colour units draw) keeps only its
// brightness. What shows is the chosen colour in the effect's own light and shade. Only values are changed, and the
// paths of textures swapped for greyed copies (GreyedTexture).
public static class EffectRecolour
{
    private const int KeyLength = 16;
    private const int SimpleColours = 4;
    private static readonly string[] ColourUnits = ["TC1", "TC2", "TC3", "TC4"];
    private static readonly string[] OtherUnits = ["TN", "TR", "TD", "TP"];

    // The brightness of a colour is its largest part, so a pure red is as bright as white.
    public static Vector3 Coloured(Vector3 rgb, Vector3 colour) => colour * Brightness(rgb);

    public static Vector3 Greyed(Vector3 rgb) => new(Brightness(rgb));

    // The textures only colour units draw. One a normal, distortion or palette unit also reads is left as it is.
    public static IReadOnlyList<string> ColourTextures(ReadOnlySpan<byte> effect)
    {
        if (AvfxChunk.Read(effect) is not { } root)
        {
            return [];
        }

        var textures = root.All("Tex").Select(texture => texture.Text ?? string.Empty).ToArray();
        var (coloured, other) = (new HashSet<int>(), new HashSet<int>());
        foreach (var particle in root.All("Ptcl"))
        {
            coloured.UnionWith(ColourUnits.SelectMany(unit => TexturesOf(particle, unit)));
            other.UnionWith(OtherUnits.SelectMany(unit => TexturesOf(particle, unit)));
        }

        return [.. coloured.Except(other).Where(index => index < textures.Length && textures[index].Length > 0).Select(index => textures[index]).Distinct()];
    }

    // The effect redrawn in the colour, its textures swapped for the greyed copies given. Nothing if it cannot be read
    // and written back exactly.
    public static byte[]? Of(ReadOnlySpan<byte> effect, Vector3 colour, IReadOnlyDictionary<string, string> greyedTextures)
    {
        if (AvfxChunk.Read(effect, out var after) is not { } root || !root.Write(after).AsSpan().SequenceEqual(effect))
        {
            return null;
        }

        foreach (var node in root.Children ?? [])
        {
            foreach (var curve in node.Descendants().Where(IsColourCurve))
            {
                Recolour(curve, rgb => TakesTheColour(node, curve) ? Coloured(rgb, colour) : Greyed(rgb));
            }

            foreach (var simple in node.Descendants().Where(chunk => chunk is { Name: "Cols", Payload.Length: SimpleColours * 4 }))
            {
                GreySimple(simple.Payload!);
            }
        }

        foreach (var texture in root.All("Tex"))
        {
            if (texture.Text is { } path && greyedTextures.TryGetValue(path, out var greyed))
            {
                texture.Payload = [.. Encoding.ASCII.GetBytes(greyed), 0];
            }
        }

        return root.Write(after);
    }

    // A particle's own colour and an effector's light take the colour. The rest only multiply it.
    private static bool TakesTheColour(AvfxChunk node, AvfxChunk curve) =>
        node.Name == "Efct" || (node.Name == "Ptcl" && node.Find("Col")?.Find("RGB") == curve);

    // Every curve without a randomness is a colour curve, and the game names each of them RGB.
    private static bool IsColourCurve(AvfxChunk chunk) =>
        chunk is { Name: "RGB", IsContainer: true } && chunk.Find("Keys") is { Payload: { } keys } && keys.Length % KeyLength == 0;

    // Each key is a frame, an easing, and red, green and blue.
    private static void Recolour(AvfxChunk curve, Func<Vector3, Vector3> recolour)
    {
        var keys = curve.Find("Keys")!.Payload!.AsSpan();
        for (var at = 0; at < keys.Length; at += KeyLength)
        {
            var key = keys.Slice(at + 4, 12);
            var rgb = recolour(new Vector3(Read(key), Read(key[4..]), Read(key[8..])));
            BinaryPrimitives.WriteSingleLittleEndian(key, rgb.X);
            BinaryPrimitives.WriteSingleLittleEndian(key[4..], rgb.Y);
            BinaryPrimitives.WriteSingleLittleEndian(key[8..], rgb.Z);
        }
    }

    // Four colours of a simple particle as red, green, blue and alpha bytes. Alpha is kept.
    private static void GreySimple(byte[] colours)
    {
        for (var at = 0; at < colours.Length; at += 4)
        {
            var brightness = Math.Max(colours[at], Math.Max(colours[at + 1], colours[at + 2]));
            colours[at] = colours[at + 1] = colours[at + 2] = brightness;
        }
    }

    // The first colour unit lists its textures in TLst. Every other unit names one in TxNo. Off, a unit draws nothing.
    private static IEnumerable<int> TexturesOf(AvfxChunk particle, string unit)
    {
        if (particle.Find(unit) is not { } found || found.Find("bEna")?.Int != 1)
        {
            return [];
        }

        return found.Find("TLst")?.Payload?.Select(index => (int)index) ?? (found.Find("TxNo")?.Int is int index and >= 0 ? [index] : []);
    }

    private static float Read(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadSingleLittleEndian(bytes);

    private static float Brightness(Vector3 rgb) => MathF.Max(rgb.X, MathF.Max(rgb.Y, rgb.Z));
}
