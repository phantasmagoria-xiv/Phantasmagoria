using System.Collections.Concurrent;
using System.Security.Cryptography;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Assets;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Net;

// The group's own models, kept on disk under their digest once the bytes are seen to match it and read as a shape the
// game's model file can hold. Anything else is never kept.
internal sealed class ModelCache(string folder, LanternLink lantern, Func<Guid?> venueHere, IPluginLog log)
{
    private const string Ending = ".phm";
    private static readonly TimeSpan AskAgainAfter = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan LibraryKeptFor = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RefusalsCheckedEvery = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan LookAgainAfter = TimeSpan.FromSeconds(1);

    private readonly ConcurrentDictionary<string, DateTimeOffset> asked = new();
    private readonly ConcurrentDictionary<string, ModelShape?> shapes = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> looked = new();
    private readonly ConcurrentDictionary<string, byte> reading = new();
    private readonly ConcurrentQueue<string> dropped = new();
    private Shelf shelf = new(default, default, []);
    private DateTimeOffset refusalsChecked;

    private sealed record Shelf(Guid Troupe, DateTimeOffset At, IReadOnlyList<GroupModel> Models, int Most = 20);

    public Func<IReadOnlyList<GroupModel>> FromTheWorkshop { get; set; } = () => [];

    private (IReadOnlyList<GroupModel> Own, IReadOnlyList<GroupModel> Shared, IReadOnlyList<GroupModel> Both) merged = ([], [], []);

    // Changes whenever the names known here may have.
    public object NamesKnown => (shelf, FromTheWorkshop());

    // A name for something a scene shows, from the group's list or the workshop's, once either has been asked for.
    public string? NameOf(string digest) =>
        (shelf.Models.FirstOrDefault(each => each.Digest == digest) ?? FromTheWorkshop().FirstOrDefault(each => each.Digest == digest))?.Name;

    // The group's own, then what the venue here subscribes to in the workshop.
    public IReadOnlyList<GroupModel> LibraryOf(Guid troupe)
    {
        var (own, shared) = (OwnLibraryOf(troupe), FromTheWorkshop());
        if (!ReferenceEquals(own, merged.Own) || !ReferenceEquals(shared, merged.Shared))
        {
            merged = (own, shared, [.. own, .. shared.Where(each => !own.Any(mine => mine.Digest == each.Digest))]);
        }

        return merged.Both;
    }

    private IReadOnlyList<GroupModel> OwnLibraryOf(Guid troupe)
    {
        var now = DateTimeOffset.UtcNow;
        var current = shelf;
        if (current.Troupe != troupe || now - current.At > LibraryKeptFor)
        {
            shelf = current = new Shelf(troupe, now, current.Troupe == troupe ? current.Models : []);
            lantern.DoQuietly(async (client, cancellation) =>
            {
                var library = await client.ListModelsAsync(troupe, cancellation);
                if (shelf.Troupe == troupe)
                {
                    shelf = shelf with { Models = library.Models, Most = library.Most };
                }
            });
        }

        return current.Models;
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
    public (int Held, int Most) CountOf(Guid troupe) => shelf.Troupe == troupe ? (shelf.Models.Count, shelf.Most) : (0, shelf.Most);

    // The group's own, which an editor may remove; not one the venue takes from the workshop.
    public bool IsTheGroupsOwn(string digest) => shelf.Models.Any(each => each.Digest == digest);

    // The shape, once it has arrived and been read. Null while it is on its way or if it could not be read. Reading and
    // checking happen away from the frame, so a large model never stalls it.
    public ModelShape? ShapeOf(string digest)
    {
        if (shapes.TryGetValue(digest, out var shape))
        {
            return shape;
        }

        var now = DateTimeOffset.UtcNow;
        if (!PictureDigest.IsOne(digest) || (looked.TryGetValue(digest, out var when) && now - when < LookAgainAfter) || !reading.TryAdd(digest, 0))
        {
            return null;
        }

        _ = Task.Run(() => Read(digest));
        return null;
    }

    private void Read(string digest)
    {
        try
        {
            var path = Path.Combine(folder, digest + Ending);
            if (!File.Exists(path))
            {
                Fetch(digest, path);
                return;
            }

            var bytes = File.ReadAllBytes(path);
            var shape = Convert.ToHexStringLower(SHA256.HashData(bytes)) == digest ? ModelShape.Read(bytes) : null;
            if (shape is null)
            {
                log.Warning("The model {Digest} could not be read and was dropped", digest);
                File.Delete(path);
            }

            shapes[digest] = shape;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not read the model {Digest}", digest);
        }
        finally
        {
            looked[digest] = DateTimeOffset.UtcNow;
            reading.TryRemove(digest, out _);
        }
    }

    public IReadOnlyList<string> DropTakenDown()
    {
        var now = DateTimeOffset.UtcNow;
        if (now - refusalsChecked > RefusalsCheckedEvery && Directory.Exists(folder))
        {
            refusalsChecked = now;
            lantern.DoQuietly(async (client, cancellation) =>
            {
                foreach (var digest in (await client.RefusedModelsAsync(cancellation)).Where(PictureDigest.IsOne))
                {
                    var path = Path.Combine(folder, digest + Ending);
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                        shapes.TryRemove(digest, out _);
                        dropped.Enqueue(digest);
                    }
                }
            });
        }

        var gone = new List<string>();
        while (dropped.TryDequeue(out var digest))
        {
            gone.Add(digest);
        }

        return gone;
    }

    private void Fetch(string digest, string path)
    {
        var now = DateTimeOffset.UtcNow;
        if (venueHere() is not { } venue || (asked.TryGetValue(digest, out var when) && now - when < AskAgainAfter))
        {
            return;
        }

        asked[digest] = now;
        lantern.DoQuietly(async (client, cancellation) =>
        {
            var bytes = await client.FetchModelAsync(venue, digest, cancellation);
            if (!Convert.ToHexStringLower(SHA256.HashData(bytes)).Equals(digest, StringComparison.Ordinal))
            {
                log.Warning("A model from Lantern did not match its name {Digest} and was not kept", digest);
                return;
            }

            Directory.CreateDirectory(folder);
            var partial = path + ".part";
            await File.WriteAllBytesAsync(partial, bytes, cancellation);
            File.Move(partial, path, overwrite: true);
            shapes[digest] = ModelShape.Read(bytes);
            asked.TryRemove(digest, out _);
        });
    }
}
