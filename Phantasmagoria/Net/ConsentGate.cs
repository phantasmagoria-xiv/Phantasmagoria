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

    // A scene the player may edit is solid where its hosts made it so, whatever the player lets others' scenes do.
    // A host sees what they build whatever they would allow as a guest.
    public bool ShowsOnlyBecauseTheyHost(SceneKind kind) => MayEditTheStage && !Book.Grants.Allows(kind) && Heeded.Allows(kind);

    private Grants Heeded => MayEditTheStage ? Book.Grants with { Blocking = true, Pictures = true, Models = true, Text = true } : Book.Grants;

    // A guest sees a show only while Lantern is on the line. A host keeps their working copy.
    public bool IsCutOff { get; set; }

    public IReadOnlyList<SceneKind> KeptBackByLantern { get; set; } = [];

    public IReadOnlyList<SceneKind> WithheldFrom(Scene whole) => [.. Heeded.WithheldFrom(whole).Union(KeptBackByLantern).Order()];

    public event Action? Asked;

    // The Adult content choice, changed here, so the account's own workshop choice can follow it.
    public event Action<bool>? AdultChosen;

    public void Notice(SharedStage? stage, bool isOnThePremises)
    {
        StageBelongsToAVenue = stage is not null;
        MayEditTheStage = stage is { MayPublish: true };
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

    public void AskAgain() => Decide(Joining.Ask, Attendance.Asked);

    public void AskEachVisit()
    {
        if (Visit is { } visit)
        {
            Remember(Book.With(visit, Joining.Ask));
        }
    }

    public void AtPublicVenues(Joining joining) => Remember(Book with { PublicVenues = joining });

    public void ShowInServerInfoBar(bool shown) => Remember(Book with { InServerInfoBar = shown });

    public void Grant(SceneKind kind, bool allowed) => Remember(Book with { Grants = Book.Grants.With(kind, allowed) });

    public void LimitFlashing(bool limited, int flashesPerSecond) => Remember(Book with { LimitsFlashing = limited, FlashesPerSecond = flashesPerSecond });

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
