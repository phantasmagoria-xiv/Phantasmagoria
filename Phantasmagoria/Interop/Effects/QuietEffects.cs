using System.Collections.Concurrent;
using System.Security.Cryptography;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Assets;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Assets;

namespace Phantasmagoria.Interop.Effects;

// Game effects played without their sound (AvfxSound): a copy of each, kept in our folder under a name of the effect's
// own length, which Penumbra serves while the stage plays it. The game's own effect is left as it is, for everyone else
// who plays it. A silenced effect never plays loud: without Penumbra, or if the copy cannot be made, it does not play.
internal sealed class QuietEffects(string folder, IDataManager data, PenumbraLink penumbra, IPluginLog log)
{
    private const string Prefix = "vfx/phantasmagoria/";
    private const int LargestEffect = 4 << 20;
    private const int ShortestName = 32;

    private static readonly Copy Unplayable = new(null, null);

    private readonly ConcurrentDictionary<string, Copy?> made = new(StringComparer.Ordinal);
    private readonly Lock writing = new();
    private bool servedNone = true;

    // GamePath is unset for an effect that cannot be silenced here. File is unset for one that makes no sound already.
    private sealed record Copy(string? GamePath, string? File);

    // What to play for an effect that must be quiet: its copy once Penumbra serves it, the effect itself if it makes no
    // sound, and nothing while the copy is being made or when it cannot be.
    public string? PathOf(string path)
    {
        if (made.TryGetValue(path, out var copy))
        {
            return copy switch
            {
                { GamePath: { } ours, File: null } => ours,
                { GamePath: { } ours } => penumbra.IsServing(ours) ? ours : null,
                _ => null,
            };
        }

        if (!penumbra.IsAvailable)
        {
            return null;
        }

        made[path] = null;
        _ = Task.Run(() =>
        {
            try
            {
                made[path] = Make(path);
            }
            catch (Exception failure)
            {
                log.Warning(failure, "{Path} could not be silenced", path);
                made[path] = Unplayable;
            }
        });
        return null;
    }

    // Called each frame with the effects the stage plays: Penumbra serves exactly the silenced copies among them.
    public void Serve(IEnumerable<SceneEffect> shown)
    {
        var files = new Dictionary<string, string>();
        foreach (var effect in shown)
        {
            if (effect.Silenced && made.TryGetValue(effect.Path, out var copy) && copy is { GamePath: { } gamePath, File: { } file })
            {
                files[gamePath] = file;
            }
        }

        if (files.Count > 0 || !servedNone)
        {
            penumbra.Serve(nameof(QuietEffects), files);
            servedNone = files.Count == 0;
        }
    }

    private Copy Make(string path)
    {
        if (data.GetFile(path)?.Data is not { Length: <= LargestEffect } effect)
        {
            return Unplayable;
        }

        if (AvfxSound.Silenced(effect) is not { } silenced)
        {
            return AvfxSound.PlaysSound(effect) ? Unplayable : new Copy(path, null);
        }

        // Penumbra may hand the game our file by its place on disk, a name the detacher does not track. So the copy
        // comes detached.
        AvfxTimeline.DetachFromCharacter(silenced);
        var digest = Convert.ToHexStringLower(SHA256.HashData(silenced))[..24];
        var file = Path.Combine(folder, $"fxq{digest}.avfx");
        lock (writing)
        {
            if (!File.Exists(file))
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(file, silenced);
            }
        }

        return new Copy(PathSwap.Fitted(Prefix, 'q' + digest, ".avfx", Math.Max(path.Length, ShortestName)), file);
    }
}
