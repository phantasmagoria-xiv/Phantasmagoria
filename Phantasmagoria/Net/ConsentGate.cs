using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Net;

// Nothing a troupe shows reaches the game unless the player joined this visit, and then only the kinds they grant.
internal sealed class ConsentGate(ConsentStore store)
{
    private (Scene Asked, Grants Under, Scene Admitted)? lastAdmission;

    public ConsentBook Book { get; private set; } = store.Load();

    public Visit? Visit { get; private set; }

    public bool IsJoined => Visit is { IsJoined: true };

    private bool StageBelongsToAVenue { get; set; }

    private bool MayEditTheStage { get; set; }

    private Guid? TroupeHere { get; set; }

    // What the player lets the group here change: its own grants if they gave it some, otherwise their usual ones.
    public Grants Granted => TroupeHere is { } troupeId ? Book.GrantsFor(troupeId) : Book.Grants;

    // A scene the player may edit is solid where its hosts made it so, whatever the player lets others' scenes do.
    // A host sees what they build whatever they would allow as a guest.
    public bool ShowsOnlyBecauseTheyHost(SceneKind kind) => MayEditTheStage && !Granted.Allows(kind) && Heeded.Allows(kind);

    private Grants Heeded => MayEditTheStage ? Granted with { Blocking = true, Pictures = true, Models = true, Text = true } : Granted;

    // A guest sees a show only while Lantern is on the line. A host keeps their working copy.
    public bool IsCutOff { get; set; }

    public IReadOnlyList<SceneKind> KeptBackByLantern { get; set; } = [];

    public IReadOnlyList<SceneKind> WithheldFrom(Scene whole) => [.. Heeded.WithheldFrom(whole).Union(KeptBackByLantern).Order()];

    public event Action? Asked;

    // The Adult content choice, changed here, so the account's own workshop choice can follow it.
    public event Action<bool>? AdultChosen;

    // A pause or a group's own grants, changed here, so Lantern can keep them for the player's other devices.
    public event Action<Guid, GroupChoice>? GroupChosen;

    public void Notice(SharedStage? stage, bool isOnThePremises)
    {
        StageBelongsToAVenue = stage is not null;
        MayEditTheStage = stage is { MayPublish: true };
        TroupeHere = stage?.TroupeId;
        var continuing = Core.Consent.Visit.Continuing(Visit, stage, isOnThePremises, Book);
        if (continuing == Visit)
        {
            return;
        }

        var isNewlyAsked = continuing is { Attendance: Attendance.Asked } && Visit is not { Attendance: Attendance.Asked };
        Visit = continuing;
        if (isNewlyAsked)
        {
            Asked?.Invoke();
        }
    }

    public Scene Admit(Scene scene)
    {
        if (!StageBelongsToAVenue)
        {
            return scene;
        }

        if (!IsJoined || IsCutOff)
        {
            return Scene.Empty;
        }

        var heeded = Heeded;
        if (lastAdmission is { } last && ReferenceEquals(last.Asked, scene) && last.Under == heeded)
        {
            return last.Admitted;
        }

        var admitted = heeded.Admit(scene);
        lastAdmission = (scene, heeded, admitted);
        return admitted;
    }

    public void JoinThisVisit()
    {
        if (Visit is { } visit)
        {
            Remember(Book.AfterJoining(visit));
            Attend(Attendance.Joined);
        }
    }

    public void Leave() => Attend(Attendance.Left);

    public void AlwaysJoin() => Decide(Joining.Always, Attendance.Joined);

    public void NeverJoin() => Decide(Joining.Never, Attendance.Declined);

    // A public open-world stage refused for its whole troupe is asked about again only once the troupe is no longer refused.
    public void AskAgain()
    {
        if (Visit is { IsSite: true, Access: VenueAccess.Public } site && Book.Troupes.GetValueOrDefault(site.TroupeId) == Joining.Never)
        {
            Remember(Book.With(site.TroupeId, Joining.Ask));
        }

        Decide(Joining.Ask, Attendance.Asked);
    }

    // From a public open-world stage: none of this troupe's stages, wherever they stand, shows the player anything.
    public void NeverJoinTheTroupe()
    {
        if (Visit is { } visit)
        {
            Remember(Book.With(visit.TroupeId, Joining.Never));
            Attend(Attendance.Declined);
        }
    }

    public void AtPublicSites(Joining joining) => Remember(Book with { PublicSites = joining == Joining.Never ? Joining.Never : Joining.Ask });

    public void AskEachVisit()
    {
        if (Visit is { } visit)
        {
            Remember(Book.With(visit, Joining.Ask));
        }
    }

    public void AtPublicVenues(Joining joining) => Remember(Book with { PublicVenues = joining });

    public void ShowAnchorMarkers(bool shown) => Remember(Book with { ShowsAnchorMarkers = shown });

    public void ShowAnchorOutlines(bool shown) => Remember(Book with { ShowsAnchorOutlines = shown });

    public void ShowInServerInfoBar(bool shown) => Remember(Book with { InServerInfoBar = shown });

    public void Grant(SceneKind kind, bool allowed) => Remember(Book with { Grants = Book.Grants.With(kind, allowed) });

    public void LimitFlashing(bool limited, int flashesPerSecond) => Remember(Book with { LimitsFlashing = limited, FlashesPerSecond = flashesPerSecond });

    // Pausing takes effect at once: the visit here, if it is the group's, turns to paused on the next frame.
    public void Pause(Guid troupeId, bool paused) => Choose(troupeId, Book.ChoiceAbout(troupeId) with { Paused = paused });

    // Null goes back to the player's usual grants.
    public void GrantFrom(Guid troupeId, Grants? grants) => Choose(troupeId, Book.ChoiceAbout(troupeId) with { Grants = grants });

    public void TakeGroupChoices(IReadOnlyList<GroupChoiceOnLantern> onLantern) => Remember(Book.WithGroupsFrom(onLantern));

    public void GroupChoiceSent(Guid troupeId, GroupChoice sent) => Remember(Book.Sent(troupeId, sent));

    private void Choose(Guid troupeId, GroupChoice choice)
    {
        Remember(Book.With(troupeId, choice));
        GroupChosen?.Invoke(troupeId, Book.ChoiceAbout(troupeId));
    }

    public void GrantAdult(bool allowed)
    {
        Remember(Book with { Grants = Book.Grants with { Adult = allowed } });
        AdultChosen?.Invoke(allowed);
    }

    private void Attend(Attendance attendance)
    {
        if (Visit is { } visit)
        {
            Visit = visit with { Attendance = attendance };
        }
    }

    private void Decide(Joining joining, Attendance attendance)
    {
        if (Visit is { } visit)
        {
            Remember(Book.With(visit, joining));
            Attend(attendance);
        }
    }

    private void Remember(ConsentBook book)
    {
        Book = book;
        store.Save(book);
    }
}
