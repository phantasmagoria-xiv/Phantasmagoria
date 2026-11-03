using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Net;

// What the venue here subscribes to in the workshop, asked for again every minute while the player is in it. Its
// pictures and models join the group's own in the studio, named so the host can tell them apart.
internal sealed class WorkshopCache(LanternLink lantern, Func<Guid?> venueHere)
{
    private static readonly TimeSpan AskedEvery = TimeSpan.FromMinutes(1);

    private Held held = new(null, default, WorkshopShelf.Empty, [], []);

    private sealed record Held(Guid? Venue, DateTimeOffset At, WorkshopShelf Shelf, IReadOnlyList<GroupPicture> Pictures, IReadOnlyList<GroupModel> Models);

    public WorkshopShelf Shelf => Current.Shelf;

    public IReadOnlyList<GroupPicture> Pictures => Current.Pictures;

    public IReadOnlyList<GroupModel> Models => Current.Models;

    // The venue here, as the subscriptions were last asked for.
    public Guid? Venue => Current.Venue;

    public bool Subscribes(Guid itemId) => Current.Shelf.Items.Any(item => item.Id == itemId);

    // Asked for again on the next look, after the player subscribed or unsubscribed here.
    public void Refresh()
    {
        held = held with { At = default };
    }

    private Held Current
    {
        get
        {
            var venue = venueHere();
            var now = DateTimeOffset.UtcNow;
            var current = held;
            if (current.Venue != venue || now - current.At > AskedEvery)
            {
                held = current = current.Venue == venue ? current with { At = now } : new Held(venue, now, WorkshopShelf.Empty, [], []);
                if (venue is { } asked)
                {
                    lantern.DoQuietly(async (client, cancellation) =>
                    {
                        var items = await client.SubscribedAsync(asked, cancellation);
                        if (held.Venue == asked)
                        {
                            held = Shelved(asked, items);
                        }
                    });
                }
            }

            return current;
        }
    }

    private static Held Shelved(Guid venue, IReadOnlyList<WorkshopItem> items) => new(
        venue,
        DateTimeOffset.UtcNow,
        new WorkshopShelf(items),
        [.. items.Where(item => !item.IsModel).Select(item => new GroupPicture(item.Current, Named(item), item.Width ?? 1, item.Height ?? 1, item.Frames))],
        [.. items.Where(item => item.IsModel).Select(item => new GroupModel(item.Current, Named(item), item.Triangles ?? 0, item.Frames, item.Picture))]);

    private static string Named(WorkshopItem item) => item.Adult ? $"{item.Name} (workshop, adult)" : $"{item.Name} (workshop)";
}
