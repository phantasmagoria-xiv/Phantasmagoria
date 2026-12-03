using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Net;

// What the player reaches in the workshop: their own shelf, the shelf of the group whose venue they stand in, and the
// items behind any workshop picture or model a scene places, so each shows as its newest on any stage. The shelves are
// asked for again every minute while in use. Their pictures and models join the group's own in the studio, named so the
// host can tell them apart.
internal sealed class WorkshopCache(LanternLink lantern, Func<Guid?> groupHere)
{
    private static readonly TimeSpan AskedEvery = TimeSpan.FromMinutes(1);

    private readonly NewestAsked newest = new();
    private readonly ConditionalWeakTable<Scene, Scene> looked = [];

    private Kept mine = Kept.Nothing(null);
    private Kept group = Kept.Nothing(null);
    private ImmutableDictionary<Guid, WorkshopItem> found = ImmutableDictionary<Guid, WorkshopItem>.Empty;
    private (Kept? Mine, Kept? Group, ImmutableDictionary<Guid, WorkshopItem>? Found, WorkshopShelf Shelf) reached = (null, null, null, WorkshopShelf.Empty);
    private (Kept? Mine, Kept? Group, IReadOnlyList<GroupPicture> Pictures, IReadOnlyList<GroupModel> Models) shelved = (null, null, [], []);
    private DateTimeOffset lookedAt;

    private sealed record Kept(Guid? Owner, DateTimeOffset At, IReadOnlyList<WorkshopItem> Items, IReadOnlyList<GroupPicture> Pictures, IReadOnlyList<GroupModel> Models)
    {
        public static Kept Nothing(Guid? owner) => new(owner, default, [], [], []);

        public static Kept Of(Guid? owner, IReadOnlyList<WorkshopItem> items) => new(
            owner,
            DateTimeOffset.UtcNow,
            items,
            [.. items.Where(item => !item.IsModel).Select(PictureOf)],
            [.. items.Where(item => item.IsModel).Select(ModelOf)]);
    }

    // As Pictures and Models offer it: its newest version, named so the host can tell it from the group's own.
    public static GroupPicture PictureOf(WorkshopItem item) => new(item.Current, Named(item), item.Width ?? 1, item.Height ?? 1, item.Frames);

    public static GroupModel ModelOf(WorkshopItem item) => new(item.Current, Named(item), item.Triangles ?? 0, item.Frames, item.Picture);

    public IReadOnlyList<WorkshopItem> MyShelf => Mine.Items;

    public IReadOnlyList<GroupPicture> MyPictures => Mine.Pictures;

    public IReadOnlyList<GroupModel> MyModels => Mine.Models;

    public IReadOnlyList<WorkshopItem> GroupShelf => Group.Items;

    public IReadOnlyList<GroupPicture> GroupPictures => Group.Pictures;

    public IReadOnlyList<GroupModel> GroupModels => Group.Models;

    // The group whose shelf was last asked for.
    public Guid? GroupAsked => Group.Owner;

    // Both shelves, each picture and model once.
    public IReadOnlyList<GroupPicture> Pictures => Shelved().Pictures;

    public IReadOnlyList<GroupModel> Models => Shelved().Models;

    // Everything reached here, made again whenever any of it changes. The player's own shelf is asked for only while a panel
    // shows it. A scene's digests are looked up anyway.
    public WorkshopShelf Shelf
    {
        get
        {
            var (kept, held, lookedUp) = (mine, Group, found);
            if (!ReferenceEquals(kept, reached.Mine) || !ReferenceEquals(held, reached.Group) || !ReferenceEquals(lookedUp, reached.Found))
            {
                reached = (kept, held, lookedUp, WorkshopShelf.Of(kept.Items, held.Items, [.. lookedUp.Values]));
            }

            return reached.Shelf;
        }
    }

    public bool OnMyShelf(Guid item) => Mine.Items.Any(each => each.Id == item);

    public bool OnGroupShelf(Guid item) => Group.Items.Any(each => each.Id == item);

    // Whether a digest is known to be the workshop's, so it is fetched as the workshop's wherever the player is.
    public bool Knows(string digest) => Shelf.Knows(digest);

    public string? NameOf(string digest) => Shelf.ItemOf(digest) is { } item ? Named(item) : null;

    // Both shelves are asked for again on the next look, after the player changed one.
    public void Refresh()
    {
        mine = mine with { At = default };
        group = group with { At = default };
    }

    // The scene as the player is shown it. Digests it places that no shelf holds are asked about now and then, so an older
    // version placed by anyone shows as the newest wherever the scene is.
    public Scene Applied(Scene scene, bool showsAdult)
    {
        var now = DateTimeOffset.UtcNow;
        if (!looked.TryGetValue(scene, out _) || now - lookedAt > AskedEvery)
        {
            looked.AddOrUpdate(scene, scene);
            lookedAt = now;
            LookUp(WorkshopShelf.DigestsIn(scene), now);
        }

        return Shelf.Applied(scene, showsAdult);
    }

    private void LookUp(IReadOnlyCollection<string> placed, DateTimeOffset now)
    {
        if (placed.Count == 0 || lantern.State != LinkState.Linked)
        {
            return;
        }

        var shelves = WorkshopShelf.Of(mine.Items, Group.Items);
        var asking = newest.ToAsk(placed, shelves.Knows, now);
        if (asking.Count == 0)
        {
            return;
        }

        lantern.DoQuietly(async (client, cancellation) =>
        {
            IReadOnlyList<WorkshopItem> items;
            try
            {
                items = await client.NewestAsync(asking, cancellation);
            }
            catch
            {
                newest.Forget(asking);
                throw;
            }

            if (items.Count > 0)
            {
                found = found.SetItems(items.Select(item => KeyValuePair.Create(item.Id, item)));
            }
        });
    }

    private (Kept? Mine, Kept? Group, IReadOnlyList<GroupPicture> Pictures, IReadOnlyList<GroupModel> Models) Shelved()
    {
        var (kept, held) = (Mine, Group);
        if (!ReferenceEquals(kept, shelved.Mine) || !ReferenceEquals(held, shelved.Group))
        {
            shelved = (kept, held, [.. held.Pictures.Concat(kept.Pictures).DistinctBy(each => each.Digest)], [.. held.Models.Concat(kept.Models).DistinctBy(each => each.Digest)]);
        }

        return shelved;
    }

    private Kept Mine
    {
        get
        {
            var current = mine;
            if (DateTimeOffset.UtcNow - current.At > AskedEvery && lantern.State == LinkState.Linked)
            {
                mine = current = current with { At = DateTimeOffset.UtcNow };
                lantern.DoQuietly(async (client, cancellation) => mine = Kept.Of(null, (await client.MyShelfAsync(cancellation)).Items));
            }

            return current;
        }
    }

    private Kept Group
    {
        get
        {
            var troupe = groupHere();
            var now = DateTimeOffset.UtcNow;
            var current = group;
            if (current.Owner != troupe || now - current.At > AskedEvery)
            {
                group = current = current.Owner == troupe ? current with { At = now } : Kept.Nothing(troupe) with { At = now };
                if (troupe is { } asked)
                {
                    lantern.DoQuietly(async (client, cancellation) =>
                    {
                        var shelf = await client.GroupShelfAsync(asked, cancellation);
                        if (group.Owner == asked)
                        {
                            group = Kept.Of(asked, shelf.Items);
                        }
                    });
                }
            }

            return current;
        }
    }

    private static string Named(WorkshopItem item) => item.Adult ? $"{item.Name} (workshop, adult)" : $"{item.Name} (workshop)";
}
