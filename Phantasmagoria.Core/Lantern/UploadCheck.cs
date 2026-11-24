using System.Buffers.Binary;
using System.Text.Json;

namespace Phantasmagoria.Core.Lantern;

public enum UploadKind
{
    Picture,
    Model,
}

// What Lantern takes, asked here before anything is sent so a plain mistake is told at once and not after a long upload.
// Only the cheap part is checked: Lantern still reads the whole file, and its refusal, a model's triangles for instance,
// is shown as it gives it.
public static class UploadCheck
{
    public const int LongestName = 60;
    public const long LargestPicture = 8 * 1024 * 1024;
    public const long LargestModel = 16 * 1024 * 1024;

    private const uint GltfMagic = 0x4654_6C67;
    private const uint JsonChunk = 0x4E4F_534A;
    private const int GltfHeader = 12;

    public static IReadOnlyList<string> Endings(UploadKind kind) =>
        kind == UploadKind.Picture ? [".png", ".jpg", ".jpeg", ".webp", ".gif"] : [".glb"];

    public static long Largest(UploadKind kind) => kind == UploadKind.Picture ? LargestPicture : LargestModel;

    // Asked of what the folder says of the file, so a file that could never be taken is not read at all.
    public static string? WhyNotBeforeReading(UploadKind kind, string path, long bytes)
    {
        if (!Endings(kind).Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
        {
            return kind == UploadKind.Picture ? "Choose a PNG, JPEG, WebP or GIF picture." : "Choose a binary glTF (.glb) model.";
        }

        if (bytes == 0)
        {
            return "That file is empty.";
        }

        return bytes > Largest(kind)
            ? $"That {Noun(kind)} is {DescribeSize(bytes)}. The most is {DescribeSize(Largest(kind))}."
            : null;
    }

    // Asked of the file itself, once read: that it is what its name says it is.
    public static string? WhyNot(UploadKind kind, ReadOnlySpan<byte> file)
    {
        if (file.Length == 0)
        {
            return "That file is empty.";
        }

        if (file.Length > Largest(kind))
        {
            return $"That {Noun(kind)} is {DescribeSize(file.Length)}. The most is {DescribeSize(Largest(kind))}.";
        }

        return kind == UploadKind.Picture ? WhyNotAPicture(file) : WhyNotAModel(file);
    }

    public static string? WhyNotNamed(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return "Give it a name.";
        }

        return trimmed.EnumerateRunes().Count() > LongestName ? $"Keep the name to {LongestName} characters." : null;
    }

    // The file's own name, without its ending, dashes or underscores, as the website suggests it.
    public static string NameFrom(string path)
    {
        var words = string.Join(' ', Path.GetFileNameWithoutExtension(path).Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (words.Length <= LongestName)
        {
            return words;
        }

        var kept = char.IsHighSurrogate(words[LongestName - 1]) ? LongestName - 1 : LongestName;
        return words[..kept].TrimEnd();
    }

    public static string DescribeSize(long bytes) =>
        bytes < 1024 * 1024 ? $"{Math.Max(1, (long)Math.Round(bytes / 1024d))} KB" : $"{bytes / (1024d * 1024d):0.#} MB";

    private static string Noun(UploadKind kind) => kind == UploadKind.Picture ? "picture" : "model";

    private static string? WhyNotAPicture(ReadOnlySpan<byte> file)
    {
        var isPng = file.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        var isJpeg = file.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]);
        var isGif = file.StartsWith("GIF87a"u8) || file.StartsWith("GIF89a"u8);
        var isWebP = file.Length >= 12 && file.StartsWith("RIFF"u8) && file[8..12].SequenceEqual("WEBP"u8);
        return isPng || isJpeg || isGif || isWebP ? null : "That file isn't a PNG, JPEG, WebP or GIF picture, whatever its name says.";
    }

    // The header and the description that opens a binary glTF file, as Lantern reads them first.
    private static string? WhyNotAModel(ReadOnlySpan<byte> file)
    {
        if (file.Length < GltfHeader + 8 || BinaryPrimitives.ReadUInt32LittleEndian(file) != GltfMagic)
        {
            return "That file isn't a binary glTF (.glb) model.";
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(file[4..]) is var version and not 2)
        {
            return $"That model is glTF version {version}. Export it again as glTF 2.0.";
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(file[8..]);
        var chunk = BinaryPrimitives.ReadUInt32LittleEndian(file[GltfHeader..]);
        if (length > file.Length || GltfHeader + 8L + chunk > length)
        {
            return "That model file is cut short.";
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(file[(GltfHeader + 4)..]) != JsonChunk)
        {
            return "That file isn't a binary glTF (.glb) model.";
        }

        try
        {
            using var description = JsonDocument.Parse(file.Slice(GltfHeader + 8, (int)chunk).ToArray());
            return description.RootElement.ValueKind == JsonValueKind.Object
                && description.RootElement.TryGetProperty("extensionsRequired", out var required)
                && required.ValueKind == JsonValueKind.Array
                && required.GetArrayLength() > 0
                ? "The model needs a glTF extension Lantern can't read. Export it again without compression."
                : null;
        }
        catch (JsonException)
        {
            return "The model's description couldn't be read.";
        }
    }
}
