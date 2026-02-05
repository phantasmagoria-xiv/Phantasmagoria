using System.IO.Compression;

namespace Phantasmagoria.Core.Scenes;

public sealed record ShareCodeReading(Scene? Scene, string? Refusal);

// A tableau as text: a versioned prefix, then Base64 of the Brotli-compressed tableau document.
public static class ShareCode
{
    public const string Prefix = "PHM1:";
    public const int LargestTableau = 256 * 1024;
    public const int LongestCode = 360_000;

    public static string? Of(Scene scene)
    {
        var tableau = TableauWire.ToBytes(scene);
        if (tableau.Length > LargestTableau)
        {
            return null;
        }

        using var packed = new MemoryStream();
        using (var packer = new BrotliStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            packer.Write(tableau);
        }

        return Prefix + Convert.ToBase64String(packed.ToArray());
    }

    public static ShareCodeReading Read(string? text)
    {
        var code = text?.Trim() ?? string.Empty;
        if (code.Length == 0)
        {
            return Refused("Paste a share code first.");
        }

        if (code.Length > LongestCode)
        {
            return Refused("That is too long to be a share code.");
        }

        if (!code.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return Refused($"A share code starts with {Prefix}");
        }

        var packed = new byte[code.Length];
        if (!Convert.TryFromBase64Chars(code.AsSpan(Prefix.Length), packed, out var packedLength) || packedLength == 0)
        {
            return Refused("The share code is damaged or incomplete.");
        }

        if (Unpacked(packed.AsSpan(0, packedLength)) is not { } tableau)
        {
            return Refused("The share code is damaged, incomplete, or holds more than a tableau may.");
        }

        return TableauWire.FromBytes(tableau) switch
        {
            null => Refused("The share code holds more than a stage allows, or is not a tableau."),
            { IsEmpty: true } => Refused("The share code holds an empty stage."),
            var scene => new ShareCodeReading(scene, null),
        };
    }

    // Never unpacks more than a tableau may hold, however far the packed bytes claim to expand.
    private static byte[]? Unpacked(ReadOnlySpan<byte> packed)
    {
        var tableau = new byte[LargestTableau + 1];
        try
        {
            using var unpacker = new BrotliStream(new MemoryStream(packed.ToArray()), CompressionMode.Decompress);
            var length = unpacker.ReadAtLeast(tableau, tableau.Length, throwOnEndOfStream: false);
            return length <= LargestTableau ? tableau[..length] : null;
        }
        catch (Exception failure) when (failure is InvalidDataException or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    private static ShareCodeReading Refused(string why) => new(null, why);
}
