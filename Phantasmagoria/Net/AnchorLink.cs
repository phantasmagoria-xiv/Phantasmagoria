using System.Collections.Concurrent;
using System.Numerics;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Net;

// The Projection Anchors near the player, and the work of setting them down. Lantern lists the squares of the open world
// that hold an anchor this player may see, as daily fingerprints. The plugin checks its own square and the eight around it
// here, and asks Lantern about a square only when it is listed. Lantern hears of a place only where an anchor stands.
internal sealed class AnchorLink(LanternLink link)
{
    private readonly PublicVenueCache cells = new(() => DateTimeOffset.UtcNow);
    private readonly ConcurrentQueue<Action> arrivals = new();
    private readonly Dictionary<string, IReadOnlyList<AnchorSighting>> sitesByCell = new(StringComparer.Ordinal);
    private readonly HashSet<string> cellsAsked = new(StringComparer.Ordinal);
    private volatile bool isAskingForCells;
    private (uint World, uint Territory, int Instance)? where;
    private string? cellsVersion;

    // Every anchor known in the square around the player, as Lantern described it.
    public IReadOnlyList<AnchorSighting> Sites { get; private set; } = [];

    public IReadOnlyList<SiteAnchor> Known { get; private set; } = [];

    // Each group's anchors and slots, as last asked for.
    public IReadOnlyDictionary<Guid, GroupAnchors> Groups => groups;

    private readonly ConcurrentDictionary<Guid, GroupAnchors> groups = new();

    public string? Notice { get; private set; }

    public bool NoticeIsBad { get; private set; }

    public bool IsBusy { get; private set; }

    public AnchorSighting? SightingOf(Guid anchorId) => Sites.FirstOrDefault(sighting => sighting.Anchor.Id == anchorId);

    // Cheap to call every frame, on the framework thread, which alone touches what is known.
    public void Follow(StageLocation location, int instance, Vector3? position)
    {
        while (arrivals.TryDequeue(out var arrival))
        {
            arrival();
        }

        if (link.State != LinkState.Linked || link.CharacterIsAdded != true || !location.TakesAnchors || position is not { } at)
        {
            if (!location.TakesAnchors)
            {
                Forget();
            }

            return;
        }

        KeepCellsCurrent();
        var here = (location.WorldId, location.TerritoryType, instance);
        if (here != where)
        {
            Forget();
            where = here;
        }

        if (cells.List.Version is { } version && version != cellsVersion)
        {
            cellsVersion = version;
            cellsAsked.Clear();
            foreach (var gone in sitesByCell.Keys.Where(key => !cells.List.Lists(key)).ToList())
            {
                sitesByCell.Remove(gone);
            }

            Gather();
        }

        foreach (var cell in AnchorCell.ToCheck(location.WorldId, location.TerritoryType, instance, at))
        {
            var key = cell.Key;
            if (cells.List.Lists(key) && cellsAsked.Add(key))
            {
                LookUp(key, here);
            }
        }
    }

    // After the player changes an anchor, the squares are asked about again, and the list with them.
    public void AskAgain()
    {
        cells.AskAgainSoon();
        cellsAsked.Clear();
    }

    public void ListGroup(Guid troupeId) => link.Do(async (lantern, cancellation) => groups[troupeId] = await lantern.ListAnchorsAsync(troupeId, cancellation));

    // A group's anchors as the Stages panel asked for them, kept here too.
    public void Keep(Guid troupeId, GroupAnchors group) => groups[troupeId] = group;

    public void SetDown(Guid troupeId, string name, AnchorGround ground, AnchorFootprint footprint, string visibility) =>
        Change("Set down.", (lantern, cancellation) => lantern.SetDownAnchorAsync(troupeId, name, ground, footprint, visibility, cancellation));

    // The account is asked for again after, as its personal group may be new.
    public void SetDownPersonal(string name, AnchorGround ground, AnchorFootprint footprint, string visibility) =>
        Change("Set down.", (lantern, cancellation) => lantern.SetDownPersonalAnchorAsync(name, ground, footprint, visibility, cancellation), link.Refresh);

    public void Move(AnchorView anchor, AnchorGround ground) =>
        Change("Moved here.", (lantern, cancellation) => lantern.MoveAnchorAsync(anchor.Id, ground, cancellation));

    public void Turn(AnchorView anchor, int rotation) =>
        Change(null, (lantern, cancellation) => lantern.TurnAnchorAsync(anchor.Id, rotation, cancellation));

    public void Reshape(AnchorView anchor, AnchorShape shape, AnchorSize size) =>
        Change("Changed.", (lantern, cancellation) => lantern.ReshapeAnchorAsync(anchor.Id, shape, size, cancellation));

    public void ShowTo(AnchorView anchor, string visibility) =>
        Change(visibility == AnchorView.Public ? "Asked to make it public." : "Made private.", (lantern, cancellation) => lantern.ShowAnchorToAsync(anchor.Id, visibility, cancellation));

    public void Renew(AnchorView anchor) =>
        Change("Renewed.", (lantern, cancellation) => lantern.RenewAnchorAsync(anchor.Id, cancellation));

    public void Remove(AnchorView anchor)
    {
        (IsBusy, Notice, NoticeIsBad) = (true, null, false);
        link.Do(async (lantern, cancellation) =>
        {
            var removed = false;
            try
            {
                await lantern.RemoveAnchorAsync(anchor.Id, cancellation);
                removed = true;
                arrivals.Enqueue(() =>
                {
                    foreach (var key in sitesByCell.Keys.ToList())
                    {
                        sitesByCell[key] = [.. sitesByCell[key].Where(sighting => sighting.Anchor.Id != anchor.Id)];
                    }

                    Gather();
                    AskAgain();
                    Notice = "Removed.";
                });
                groups[anchor.TroupeId] = await lantern.ListAnchorsAsync(anchor.TroupeId, cancellation);
            }
            catch (Exception failure) when (!removed && failure is LanternException or HttpRequestException)
            {
                arrivals.Enqueue(() => (Notice, NoticeIsBad) = ($"Not removed: {failure.Message}", true));
                throw;
            }
            finally
            {
                arrivals.Enqueue(() => IsBusy = false);
            }
        });
    }

    // What Lantern answers takes the anchor's place at once, so its outline follows before the squares are asked again.
    private void Change(string? done, Func<LanternClient, CancellationToken, Task<AnchorView>> asking, Action? after = null)
    {
        (IsBusy, Notice, NoticeIsBad) = (true, null, false);
        link.Do(async (lantern, cancellation) =>
        {
            var changed = false;
            try
            {
                var answered = await asking(lantern, cancellation);
                changed = true;
                arrivals.Enqueue(() =>
                {
                    Take(answered);
                    AskAgain();
                    Notice = done;
                    after?.Invoke();
                });
                groups[answered.TroupeId] = await lantern.ListAnchorsAsync(answered.TroupeId, cancellation);
            }
            // Lantern's reason is said beside the anchor, as well as in Settings.
            catch (Exception failure) when (!changed && failure is LanternException or HttpRequestException)
            {
                arrivals.Enqueue(() => (Notice, NoticeIsBad) = ($"Not changed: {failure.Message}", true));
                throw;
            }
            finally
            {
                arrivals.Enqueue(() => IsBusy = false);
            }
        });
    }

    private void Take(AnchorView answered)
    {
        var held = SightingOf(answered.Id);
        var sighting = new AnchorSighting(held?.Access ?? "member", answered);
        var cell = answered.Site is { } site ? AnchorCell.Of(site.WorldId, site.TerritoryType, site.Instance, site.Position).Key : null;
        foreach (var key in sitesByCell.Keys.ToList())
        {
            sitesByCell[key] = [.. sitesByCell[key].Where(known => known.Anchor.Id != answered.Id)];
        }

        if (cell is not null)
        {
            sitesByCell[cell] = [.. sitesByCell.GetValueOrDefault(cell) ?? [], sighting];
        }

        Gather();
    }

    private void KeepCellsCurrent()
    {
        if (isAskingForCells || !cells.IsDue)
        {
            return;
        }

        isAskingForCells = true;
        var held = cells.HeldVersion;
        link.DoQuietly(async (lantern, cancellation) =>
        {
            try
            {
                var fresh = await lantern.FetchAnchorCellsAsync(held, cancellation);
                arrivals.Enqueue(() => cells.Keep(fresh));
            }
            catch
            {
                arrivals.Enqueue(cells.AskedInVain);
                throw;
            }
            finally
            {
                isAskingForCells = false;
            }
        });
    }

    private void LookUp(string key, (uint, uint, int) asked)
    {
        var hash = Discovery.Hash(key, Discovery.DayOf(DateTimeOffset.UtcNow));
        link.DoQuietly(async (lantern, cancellation) =>
        {
            var found = await lantern.LookUpAnchorsAsync(hash, cancellation);
            arrivals.Enqueue(() =>
            {
                if (where == asked)
                {
                    sitesByCell[key] = found;
                    Gather();
                }
            });
        });
    }

    private void Gather()
    {
        Sites = [.. sitesByCell.Values.SelectMany(found => found).DistinctBy(sighting => sighting.Anchor.Id)];
        Known = [.. Sites.Select(sighting => sighting.Anchor.Site).OfType<SiteAnchor>()];
    }

    private void Forget()
    {
        if (where is null && sitesByCell.Count == 0)
        {
            return;
        }

        sitesByCell.Clear();
        cellsAsked.Clear();
        (Sites, Known, where) = ([], [], null);
    }
}
