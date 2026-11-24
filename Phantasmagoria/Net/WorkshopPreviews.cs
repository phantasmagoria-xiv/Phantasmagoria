using System.Collections.Concurrent;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;

namespace Phantasmagoria.Net;

// The pictures the workshop shows of what it holds, kept on disk by item and version, so a new version is fetched once
// and an old one is never shown for it. Dalamud holds the textures and lets them go once they stop being drawn.
internal sealed class WorkshopPreviews(string folder, LanternLink lantern, ITextureProvider textures)
{
    private static readonly TimeSpan AskAgainAfter = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<string, DateTimeOffset> asked = new();
    private readonly ConcurrentDictionary<string, bool> kept = new();

    // Null until it has arrived. Asking is what fetches it.
    public IDalamudTextureWrap? Of(Guid itemId, string current)
    {
        if (current.Length == 0 || !current.All(Uri.IsHexDigit))
        {
            return null;
        }

        var name = $"{itemId:N}-{current}.png";
        var path = Path.Combine(folder, name);
        if (kept.ContainsKey(name) || (File.Exists(path) && kept.TryAdd(name, true)))
        {
            return textures.GetFromFile(path).GetWrapOrDefault();
        }

        Fetch(itemId, name, path);
        return null;
    }

    private void Fetch(Guid itemId, string name, string path)
    {
        var now = DateTimeOffset.UtcNow;
        if (asked.TryGetValue(name, out var at) && now - at < AskAgainAfter)
        {
            return;
        }

        asked[name] = now;
        lantern.DoQuietly(async (client, cancellation) =>
        {
            var png = await client.FetchWorkshopPreviewAsync(itemId, cancellation);
            Directory.CreateDirectory(folder);
            var arriving = $"{path}.part";
            await File.WriteAllBytesAsync(arriving, png, cancellation);
            File.Move(arriving, path, true);
            kept.TryAdd(name, true);
        });
    }
}
