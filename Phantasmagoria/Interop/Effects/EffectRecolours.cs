using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Assets;

namespace Phantasmagoria.Interop.Effects;

// Game effects redrawn in a colour (EffectRecolour): a copy of the effect for each effect and colour, and a greyed copy
// of each texture its colour units draw, shared by every colour. The files stay in our folder, named by what they
// hold. Penumbra serves them while a scene shows them. Every guest makes its own.
internal sealed class EffectRecolours(string folder, IDataManager data, PenumbraLink penumbra, IPluginLog log)
{
    private const string Prefix = "vfx/phantasmagoria/";
    private const int LargestEffect = 4 << 20;
    private const int MostTextures = 16;

    private static readonly Copy Unrecoloured = new(null, new Dictionary<string, string>());

    private readonly ConcurrentDictionary<(string Path, uint Colour), Copy?> made = new();
    private readonly ConcurrentDictionary<string, (string GamePath, string File)?> greyed = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> endFrames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock writing = new();
    private bool servedNone = true;

    // GamePath is unset for an effect that cannot be recoloured: it plays as it is.
    private sealed record Copy(string? GamePath, IReadOnlyDictionary<string, string> Files);

    // What to play for an effect in a colour: its copy once Penumbra serves it, the effect itself if it cannot be
    // recoloured here, and nothing while the copy is being made.
    public string? PathOf(string path, Vector3 colour)
    {
        var key = (Path: path, Colour: Packed(colour));
        if (made.TryGetValue(key, out var copy))
        {
            return copy switch
            {
                null => null,
                { GamePath: null } => path,
                { GamePath: { } ours } => penumbra.IsServing(ours) ? ours : null,
            };
        }

        if (!penumbra.IsAvailable)
        {
            return path;
        }

        made[key] = null;
        _ = Task.Run(() =>
        {
            try
            {
                made[key] = Make(path, key.Colour);
            }
            catch (Exception failure)
            {
                log.Warning(failure, "{Path} could not be recoloured", path);
                made[key] = Unrecoloured;
            }
        });
        return null;
    }

    public int? EndFrameOf(string path) => endFrames.TryGetValue(path, out var frame) ? frame : null;

    // Called each frame with the recoloured effects a scene shows: Penumbra serves exactly their files.
    public void Serve(IEnumerable<SceneEffect> shown)
    {
        var files = new Dictionary<string, string>();
        foreach (var effect in shown)
        {
            if (effect.Drawn.Recolour is { } colour && made.TryGetValue((effect.Path, Packed(colour)), out var copy) && copy is not null)
            {
                foreach (var (gamePath, file) in copy.Files)
                {
                    files[gamePath] = file;
                }
            }
        }

        if (files.Count > 0 || !servedNone)
        {
            penumbra.Serve(nameof(EffectRecolours), files);
            servedNone = files.Count == 0;
        }
    }

    private Copy Make(string path, uint colour)
    {
        if (data.GetFile(path)?.Data is not { Length: <= LargestEffect } effect)
        {
            return Unrecoloured;
        }

        var files = new Dictionary<string, string>();
        var swapped = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var texture in EffectRecolour.ColourTextures(effect).Take(MostTextures))
        {
            if (greyed.GetOrAdd(texture, Grey) is { } copy)
            {
                swapped[texture] = copy.GamePath;
                files[copy.GamePath] = copy.File;
            }
        }

        var rgb = new Vector3((colour >> 16) & 0xFF, (colour >> 8) & 0xFF, colour & 0xFF) / 255f;
        if (EffectRecolour.Of(effect, rgb, swapped) is not { } recoloured)
        {
            return Unrecoloured;
        }

        // Penumbra may hand the game our file by its place on disk, a name the detacher does not track. So the copy
        // comes detached, and the effect's length is noted here.
        AvfxTimeline.DetachFromCharacter(recoloured);
        if (AvfxTimeline.EndFrame(effect) is { } frame)
        {
            endFrames[path] = frame;
        }

        var (gamePath, file) = Written('e', ".avfx", recoloured);
        files[gamePath] = file;
        return new Copy(gamePath, files);
    }

    private (string GamePath, string File)? Grey(string texture) =>
        data.GetFile(texture)?.Data is { Length: <= GreyedTexture.LargestTexture } bytes && GreyedTexture.Of(bytes) is { } grey ? Written('g', ".atex", grey) : null;

    private (string GamePath, string File) Written(char kind, string ending, byte[] bytes)
    {
        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes))[..24];
        var file = Path.Combine(folder, $"fx{kind}{digest}{ending}");
        lock (writing)
        {
            if (!File.Exists(file))
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(file, bytes);
            }
        }

        return ($"{Prefix}{kind}{digest}{ending}", file);
    }

    private static uint Packed(Vector3 colour)
    {
        var rgb = Vector3.Clamp(colour, Vector3.Zero, Vector3.One) * 255f;
        return ((uint)MathF.Round(rgb.X) << 16) | ((uint)MathF.Round(rgb.Y) << 8) | (uint)MathF.Round(rgb.Z);
    }
}
