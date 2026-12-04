using System.Collections.Concurrent;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Net;

// Every stage the player can build on or look after, across all their groups, and the changes they make to them. Each
// group's houses and anchors are asked for together. Lantern's answers wait in a queue for the framework thread. Anchors
// are kept with the AnchorLink too, so a change made there shows here, and an anchor's own changes go through it.
internal sealed class StagesLink(LanternLink link, AnchorLink anchors)
{
    private readonly ConcurrentQueue<Action> arrivals = new();
    private readonly Dictionary<Guid, IReadOnlyList<ListedVenue>> houses = [];
    private readonly Dictionary<Guid, string> problems = [];
    private readonly Dictionary<Guid, VenueDetail> details = [];
    private readonly HashSet<Guid> describing = [];
    private readonly HashSet<Guid> listedGroups = [];
    private readonly List<GroupAnchors?> anchorsSeen = [];
    private Me? meSeen;
    private int housesVersion;
    private int housesVersionSeen = -1;
    private int asking;
    private bool changing;
    private string? said;
    private bool saidIsBad;
    private bool anchorsSpeak;

    public bool HasAsked { get; private set; }

    public bool IsLoading => Volatile.Read(ref asking) > 0;

    public bool IsBusy => changing || anchors.IsBusy;

    // Waiting on a change asked for here, rather than one the Inspector's anchor controls asked for.
    public bool IsAsking => changing || (anchorsSpeak && anchors.IsBusy);

    // What the last change came to: an anchor's own changes are told by the AnchorLink.
    public string? Notice => anchorsSpeak ? anchors.Notice : said;

    public bool NoticeIsBad => anchorsSpeak ? anchors.NoticeIsBad : saidIsBad;

    public IReadOnlyList<StageSection> Sections { get; private set; } = [];

    // Why a group's stages couldn't be listed, by group.
    public IReadOnlyDictionary<Guid, string> Problems => problems;

    public string? WhyNot =>
        link.State != LinkState.Linked ? "Link this device to Lantern in Settings to see your stages."
        : link.CharacterIsAdded == false ? "Add this character to your Lantern account in Settings to see your stages."
        : link.Me is null ? "Waiting for Lantern."
        : null;

    // Cheap to call every frame, on the framework thread, which alone touches what is known. Asks once when first drawn.
    public void Follow()
    {
        while (arrivals.TryDequeue(out var arrival))
        {
            arrival();
        }

        if (!HasAsked && WhyNot is null)
        {
            Refresh();
        }
        else if (HasAsked && link.Me is { } me && WhyNot is null)
        {
            // A group joined since is listed as soon as Lantern names it.
            foreach (var group in me.Troupes.Where(group => !listedGroups.Contains(group.TroupeId)))
            {
                ListGroup(group.TroupeId);
            }
        }

        Gather();
    }

    public void Refresh()
    {
        if (WhyNot is not null || link.Me is not { } me)
        {
            return;
        }

        HasAsked = true;
        listedGroups.Clear();
        describing.Clear();
        foreach (var group in me.Troupes)
        {
            ListGroup(group.TroupeId);
        }

        foreach (var id in details.Keys.ToList())
        {
            Describe(id);
        }
    }

    public StageEntry? EntryOf(Guid id) => YourStages.Find(Sections, id);

    public VenueDetail? DetailOf(Guid id) => details.GetValueOrDefault(id);

    // Its listing is asked for once, and again after each change or refresh. One Lantern wouldn't describe waits for a refresh.
    public void WantDetail(Guid id)
    {
        if (!details.ContainsKey(id) && !describing.Contains(id) && WhyNot is null)
        {
            Describe(id);
        }
    }

    public void Rename(StageEntry entry, string name) =>
        Change(entry, "Renamed.", (lantern, cancellation) => lantern.RenameVenueAsync(entry.Id, name.Trim(), cancellation));

    public void ShowToEveryone(StageEntry entry, bool isPublic)
    {
        if (entry.Anchor is { } anchor)
        {
            anchorsSpeak = true;
            anchors.ShowTo(anchor, isPublic ? AnchorView.Public : AnchorView.Troupe);
            return;
        }

        Change(entry, isPublic ? "Made public." : "Made private.", (lantern, cancellation) => lantern.SetVenueVisibilityAsync(entry.Id, isPublic, cancellation));
    }

    public void List(StageEntry entry, bool listed, string text) =>
        Change(entry, listed ? "Listing saved." : "Taken out of the directory.", (lantern, cancellation) => lantern.SetListingAsync(entry.Id, listed, text.Trim(), cancellation));

    public void Renew(StageEntry entry)
    {
        if (entry.Anchor is { } anchor)
        {
            anchorsSpeak = true;
            anchors.Renew(anchor);
        }
    }

    public void Remove(StageEntry entry)
    {
        if (entry.Anchor is { } anchor)
        {
            anchorsSpeak = true;
            anchors.Remove(anchor);
            return;
        }

        Change(entry, "Removed.", (lantern, cancellation) => lantern.RemoveVenueAsync(entry.Id, cancellation));
    }

    private void ListGroup(Guid troupeId)
    {
        listedGroups.Add(troupeId);
        Interlocked.Increment(ref asking);
        link.DoQuietly(async (lantern, cancellation) =>
        {
            try
            {
                var listing = lantern.ListVenuesAsync(troupeId, cancellation);
                var anchored = lantern.ListAnchorsAsync(troupeId, cancellation);
                await Task.WhenAll(listing, anchored);
                var (found, group) = (await listing, await anchored);
                anchors.Keep(troupeId, group);
                arrivals.Enqueue(() =>
                {
                    houses[troupeId] = found;
                    problems.Remove(troupeId);
                    housesVersion++;
                });
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                arrivals.Enqueue(() => problems[troupeId] = "Couldn't list them: Lantern took too long to answer.");
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                arrivals.Enqueue(() => problems[troupeId] = $"Couldn't list them: {failure.Message}");
                throw;
            }
            finally
            {
                Interlocked.Decrement(ref asking);
            }
        });
    }

    private void Describe(Guid id)
    {
        describing.Add(id);
        link.DoQuietly(async (lantern, cancellation) =>
        {
            var detail = await lantern.DescribeVenueAsync(id, cancellation);
            arrivals.Enqueue(() =>
            {
                details[id] = detail;
                describing.Remove(id);
            });
        });
    }

    // After a change the group is listed again and the venue described again, and the places around the player asked
    // about again, so the stage underfoot takes its new name and standing.
    private void Change(StageEntry entry, string done, Func<LanternClient, CancellationToken, Task> change)
    {
        (changing, said, anchorsSpeak) = (true, null, false);
        link.DoQuietly(async (lantern, cancellation) =>
        {
            try
            {
                await change(lantern, cancellation);
                arrivals.Enqueue(() =>
                {
                    Speak(done);
                    details.Remove(entry.Id);
                    ListGroup(entry.Group.TroupeId);
                    if (entry.IsAnchor)
                    {
                        anchors.AskAgain();
                    }
                    else
                    {
                        link.Refresh();
                    }
                });
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                arrivals.Enqueue(() => Speak("Not changed: Lantern took too long to answer. Try again.", isBad: true));
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                arrivals.Enqueue(() => Speak($"Not changed: {failure.Message}", isBad: true));
            }
            finally
            {
                arrivals.Enqueue(() => changing = false);
            }
        });
    }

    private void Speak(string notice, bool isBad = false) => (said, saidIsBad) = (notice, isBad);

    // The sections are made again only when something they're made from has changed.
    private void Gather()
    {
        var me = link.Me;
        var held = me?.Troupes.Select(group => anchors.Groups.GetValueOrDefault(group.TroupeId)).ToList() ?? [];
        if (ReferenceEquals(me, meSeen) && housesVersion == housesVersionSeen && held.SequenceEqual(anchorsSeen, ReferenceEqualityComparer.Instance))
        {
            return;
        }

        (meSeen, housesVersionSeen) = (me, housesVersion);
        anchorsSeen.Clear();
        anchorsSeen.AddRange(held);
        var anchored = me?.Troupes.Where(group => anchors.Groups.ContainsKey(group.TroupeId)).ToDictionary(group => group.TroupeId, group => anchors.Groups[group.TroupeId]) ?? [];
        Sections = YourStages.Sections(me, houses, anchored);
    }
}
