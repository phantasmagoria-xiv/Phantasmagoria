namespace Phantasmagoria.Core.Lantern;

public enum AnnouncementTone
{
    Info,
    Caution,
    Outage,
}

public sealed record Announcement(long Id, string Message, AnnouncementTone Tone, DateTimeOffset? Ends);

internal sealed record AnnouncementsOnTheWire(IReadOnlyList<AnnouncementOnTheWire> Announcements);

internal sealed record AnnouncementOnTheWire(long Id, string Message, string Tone, long? EndsInSeconds)
{
    public Announcement Read(DateTimeOffset now) => new(
        Id,
        Message,
        Tone switch
        {
            "outage" => AnnouncementTone.Outage,
            "caution" => AnnouncementTone.Caution,
            _ => AnnouncementTone.Info,
        },
        EndsInSeconds is { } seconds ? now.AddSeconds(seconds) : null);
}

// What the service's operators want every player to know, such as planned maintenance. Each one is told once in
// chat when it first arrives, and stays on show until it ends, is withdrawn or the player puts it away.
public sealed class AnnouncementBoard(Func<DateTimeOffset> now)
{
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(5);

    private readonly HashSet<long> told = [];
    private readonly HashSet<long> putAway = [];
    private IReadOnlyList<Announcement> held = [];
    private DateTimeOffset? askedAt;

    public bool IsDue => askedAt is not { } asked || now() - asked >= RefreshEvery;

    public IReadOnlyList<Announcement> Showing => held.Where(announcement => !putAway.Contains(announcement.Id) && !HasEnded(announcement)).ToList();

    // Returns the announcements not told before, so each reaches chat only once a session.
    public IReadOnlyList<Announcement> Keep(IReadOnlyList<Announcement> current)
    {
        held = current;
        return current.Where(announcement => told.Add(announcement.Id)).ToList();
    }

    // Marked when asking starts, so a Lantern that does not answer is asked again only after the usual wait.
    public void Asking() => askedAt = now();

    public void PutAway(long id) => putAway.Add(id);

    public void Forget() => (held, askedAt) = ([], null);

    private bool HasEnded(Announcement announcement) => announcement.Ends is { } ends && ends <= now();
}
