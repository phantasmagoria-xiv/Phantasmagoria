using System.Collections.Concurrent;
using System.Security.Cryptography;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Net;

// Pictures are kept on disk under their own digest and only once the bytes are seen to match it, so what is projected
// is exactly what Lantern rebuilt, whoever asked for it.
internal sealed class PictureCache(string folder, LanternLink lantern, Func<Guid?> venueHere, IPluginLog log)
{
    private static readonly TimeSpan AskAgainAfter = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan LibraryKeptFor = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RefusalsCheckedEvery = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan RefusalsAskedAgainAfter = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, DateTimeOffset> asked = new();
    private readonly ConcurrentQueue<string> dropped = new();
    private Shelf shelf = new(default, default, []);
    private DateTimeOffset refusalsChecked;

    private sealed record Shelf(Guid Troupe, DateTimeOffset At, IReadOnlyList<GroupPicture> Images, int Most = 40);

    private readonly ConcurrentDictionary<string, PictureSheet?> sheets = new();

    // The workshop's shelves and what a scene places from it, beside the group's own list.
    public WorkshopCache? Workshop { get; set; }

    private (IReadOnlyList<GroupPicture> Own, IReadOnlyList<GroupPicture> Shared, IReadOnlyList<GroupPicture> Both) merged = ([], [], []);

    // Changes whenever the names known here may have.
    public object NamesKnown => (shelf, Workshop?.Shelf);

    // A name for something a scene shows, from the group's list or the workshop's, once either has been asked for.
    public string? NameOf(string digest) => shelf.Images.FirstOrDefault(each => each.Digest == digest)?.Name ?? Workshop?.NameOf(digest);

    // The group's own, then what the group's shelf and the player's own shelf hold.
    public IReadOnlyList<GroupPicture> LibraryOf(Guid troupe)
    {
        var (own, shared) = (OwnOf(troupe), Workshop?.Pictures ?? []);
        if (!ReferenceEquals(own, merged.Own) || !ReferenceEquals(shared, merged.Shared))
        {
            merged = (own, shared, [.. own, .. shared.Where(each => !own.Any(mine => mine.Digest == each.Digest))]);
        }

        return merged.Both;
    }

    // What the group uploaded itself, asked for again now and then while someone is looking at it.
    public IReadOnlyList<GroupPicture> OwnOf(Guid troupe)
    {
        var now = DateTimeOffset.UtcNow;
        var current = shelf;
        if (current.Troupe != troupe || now - current.At > LibraryKeptFor)
        {
            shelf = current = new Shelf(troupe, now, current.Troupe == troupe ? current.Images : []);
            lantern.DoQuietly(async (client, cancellation) =>
            {
                var library = await client.ListPicturesAsync(troupe, cancellation);
                if (shelf.Troupe == troupe)
                {
                    shelf = shelf with { Images = library.Images, Most = library.Most };
                }
            });
        }

        return current.Images;
    }

    // Asked for again on the next look, after the player uploaded or removed one here.
    public void Refresh(Guid troupe)
    {
        if (shelf.Troupe == troupe)
        {
            shelf = shelf with { At = default };
        }
    }

    // How many the group holds of the most it may, as last asked.
    public (int Held, int Most) CountOf(Guid troupe) => shelf.Troupe == troupe ? (shelf.Images.Count, shelf.Most) : (0, shelf.Most);

    // The group's own, which an editor may remove. Not one from the workshop.
    public bool IsTheGroupsOwn(string digest) => shelf.Images.Any(each => each.Digest == digest);

    // Pictures an operator took down since they were saved here are deleted, and named once so their textures can go too.
    public IReadOnlyList<string> DropTakenDown()
    {
        var now = DateTimeOffset.UtcNow;
        if (now - refusalsChecked > RefusalsCheckedEvery && Directory.Exists(folder))
        {
            refusalsChecked = now;
            lantern.DoQuietly(async (client, cancellation) =>
            {
                IReadOnlyList<string> refused;
                try
                {
                    refused = await client.RefusedPicturesAsync(cancellation);
                }
                catch
                {
                    refusalsChecked = now - RefusalsCheckedEvery + RefusalsAskedAgainAfter;
                    throw;
                }

                foreach (var digest in refused.Where(PictureDigest.IsOne))
                {
                    var path = Path.Combine(folder, $"{digest}.png");
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                        dropped.Enqueue(digest);
                    }
                }
            });
        }

        if (dropped.IsEmpty)
        {
            return [];
        }

        var gone = new List<string>();
        while (dropped.TryDequeue(out var digest))
        {
            gone.Add(digest);
        }

        return gone;
    }

    // How a moving picture's frames lie in its file, read once. Null for a still picture or one not yet here.
    public PictureSheet? SheetOf(string digest)
    {
        if (sheets.TryGetValue(digest, out var sheet))
        {
            return sheet;
        }

        if (PathOf(digest) is not { } path)
        {
            return null;
        }

        sheet = PictureSheet.Read(File.ReadAllBytes(path));
        sheets[digest] = sheet;
        return sheet;
    }

    public string? PathOf(string digest)
    {
        if (!PictureDigest.IsOne(digest))
        {
            return null;
        }

        var path = Path.Combine(folder, $"{digest}.png");
        if (File.Exists(path))
        {
            return path;
        }

        Fetch(digest, path);
        return null;
    }

    private void Fetch(string digest, string path)
    {
        var now = DateTimeOffset.UtcNow;
        if (asked.TryGetValue(digest, out var when) && now - when < AskAgainAfter)
        {
            return;
        }

        // The group's own come through the venue here, which passes on the workshop's too. The workshop's come straight
        // from it wherever the player is.
        var venue = Workshop?.Knows(digest) == true ? null : venueHere();

        asked[digest] = now;
        lantern.DoQuietly(async (client, cancellation) =>
        {
            var png = venue is { } through ? await client.FetchPictureAsync(through, digest, cancellation) : await client.FetchWorkshopPictureAsync(digest, cancellation);
            if (!Convert.ToHexStringLower(SHA256.HashData(png)).Equals(digest, StringComparison.Ordinal))
            {
                log.Warning("A picture from Lantern did not match its name {Digest} and was not kept", digest);
                return;
            }

            Directory.CreateDirectory(folder);
            var partial = path + ".part";
            await File.WriteAllBytesAsync(partial, png, cancellation);
            File.Move(partial, path, overwrite: true);
            asked.TryRemove(digest, out _);
        });
    }
}
