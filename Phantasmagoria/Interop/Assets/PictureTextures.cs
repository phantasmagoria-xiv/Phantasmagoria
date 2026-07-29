using System.Collections.Concurrent;
using System.Numerics;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Assets;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Text;
using Phantasmagoria.Net;

namespace Phantasmagoria.Interop.Assets;

// Each group picture written once as a game texture, its first frame for a moving one, shared by every poster and
// covered furnishing. The game paths that are given it are remembered, so moving pictures can be found and played.
internal sealed class PictureTextures(string folder, ITextureProvider textures, ITextureReadbackProvider readback, PictureCache pictures)
{
    public const string Prefix = "bg/phantasmagoria/";
    private const int Rgba8 = 28;

    private readonly ConcurrentDictionary<string, Task<string>> written = new();
    private readonly ConcurrentDictionary<string, string> digestByGamePath = new();

    public string Folder => folder;

    // The file on disk, once the picture has arrived and been written. Null while it has not arrived.
    public Task<string>? FileOf(string digest)
    {
        if (written.TryGetValue(digest, out var writing))
        {
            return writing;
        }

        if (pictures.PathOf(digest) is not { } picture)
        {
            return null;
        }

        writing = written.GetOrAdd(digest, _ => Task.Run(() => WriteAsync(digest, picture)));
        writing.ContinueWith(_ => written.TryRemove(digest, out var _), TaskContinuationOptions.OnlyOnFaulted);
        return writing;
    }

    // A picture the plugin drew itself, such as a sign, written under its own name as group pictures are.
    public Task<string> Drawn(string key, PaintedSign painted) => written.GetOrAdd(key, _ => Task.Run(async () =>
    {
        var file = Path.Combine(folder, key + ".tex");
        if (!File.Exists(file))
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllBytesAsync(file, GameTexture.FromRgba(painted.Rgba, painted.Width, painted.Height));
        }

        return file;
    }));

    // A game path of exactly the given length for the picture's texture, so it can stand in a material's own string.
    public string GamePathFor(string digest, char use, int length)
    {
        var gamePath = PathSwap.Fitted(Prefix, use + digest, ".tex", length);
        digestByGamePath[gamePath] = digest;
        return gamePath;
    }

    public string? DigestOf(string gamePath) => digestByGamePath.GetValueOrDefault(gamePath);

    // A name ending in one of our written texture files, as Penumbra may give it.
    public string? DigestOfFile(string name) =>
        name.EndsWith(".tex", StringComparison.OrdinalIgnoreCase) && Path.GetFileNameWithoutExtension(name.Replace('\\', '/').Split('/')[^1]) is var stem && written.ContainsKey(stem)
            ? stem
            : null;

    public void Forget(string digest)
    {
        written.TryRemove(digest, out _);
        foreach (var gamePath in digestByGamePath.Where(pair => pair.Value == digest).Select(pair => pair.Key).ToArray())
        {
            digestByGamePath.TryRemove(gamePath, out _);
        }

        var file = Path.Combine(folder, digest + ".tex");
        if (File.Exists(file))
        {
            File.Delete(file);
        }
    }

    private async Task<string> WriteAsync(string digest, string picture)
    {
        var file = Path.Combine(folder, digest + ".tex");
        if (!File.Exists(file))
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllBytesAsync(file, await TextureOf(picture));
        }

        return file;
    }

    private async Task<byte[]> TextureOf(string picture)
    {
        var bytes = await File.ReadAllBytesAsync(picture);
        var sheet = PictureSheet.Read(bytes);
        using var whole = await textures.CreateFromImageAsync(bytes);
        var crop = new TextureModificationArgs { DxgiFormat = Rgba8 };
        if (sheet is not null)
        {
            var (u0, v0, u1, v1) = sheet.Corners(0);
            crop = crop with { Uv0 = new Vector2(u0, v0), Uv1 = new Vector2(u1, v1) };
        }

        var (specification, raw) = await readback.GetRawImageAsync(whole, crop);
        var (width, height, pitch) = (specification.Width, specification.Height, specification.Pitch);
        var packed = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            Buffer.BlockCopy(raw, row * pitch, packed, row * width * 4, width * 4);
        }

        return GameTexture.FromRgba(packed, width, height);
    }
}
