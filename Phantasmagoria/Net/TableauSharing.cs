using System.Collections.Concurrent;
using System.Diagnostics;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Diagnostics;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Storage;
using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Net;

// Keeps the stage the player stands on in step with what its venue's hosts show there, once the player has joined.
// While the live line is open, edits travel both ways as they happen. Without it, Lantern is asked once on arrival.
internal sealed class TableauSharing : IDisposable
{
    private static readonly TimeSpan BetweenLiveEdits = TimeSpan.FromMilliseconds(66);
    private static readonly TimeSpan ShowOutlastsTheLineBy = TimeSpan.FromSeconds(10);

    private readonly IFramework framework;
    private readonly LanternLink link;
    private readonly LiveLink live;
    private readonly SceneRealiser realiser;
    private readonly SharedCopyStore copies;
    private readonly ConsentGate consent;
    private readonly VenueCache venues;
    private Guid? forgottenVenue;
    private readonly ConcurrentQueue<Action> arrivals = new();
    private readonly Stopwatch sinceLastLiveEdit = Stopwatch.StartNew();
    private SharedCopy? copy;
    private bool copyIsUnsaved;
    private Scene? publishedMeanwhile;
    private Scene? heldByTheRoom;
    private bool heardFromTheRoom;
    private long latestOnLantern;
    private int comparedRevision = -1;
    private bool hasLocalChanges;
    private readonly Stopwatch sinceTheLineDropped = new();
    private bool wasLiveThisVisit;
    private Scene? roomWhenTheLineDropped;
    private (string StageKey, Guid VenueId, Scene Room)? roomWhenLeft;
    private readonly UnsavedEdits unsaved = new();
    private readonly Stopwatch sinceARefusal = new();
    private TimeSpan waitAfterARefusal;
    private bool wasJustRefused;
    private bool wasEditLive;
    private Scene? publishing;
    private (int Revision, Scene? Room) comparedForLive;
    private Wire.SceneKinds accepting = new();
    private (string? StageKey, Holding Holding) held;

    public TableauSharing(IFramework framework, LanternLink link, LiveLink live, SceneRealiser realiser, SharedCopyStore copies, ConsentGate consent, VenueCache venues)
    {
        this.venues = venues;
        live.Have = () => Stage is { } stage ? venues.Peek(stage)?.Digest ?? string.Empty : string.Empty;
        this.framework = framework;
        this.link = link;
        this.live = live;
        this.realiser = realiser;
        this.copies = copies;
        this.consent = consent;
        wasEditLive = link.Settings.EditLive;
        framework.Update += OnFrameworkUpdate;
    }

    public SharedStage? Stage { get; private set; }

    public Func<bool> PreloadTheWard { get; set; } = () => true;

    // The Projection Anchors around the player, as Lantern described them.
    public Func<IReadOnlyList<AnchorSighting>> SitesHere { get; set; } = () => [];

    // How the last snapshot arrived, for the Diagnostics page.
    public string LastArrival { get; private set; } = "Nothing yet";

    // The venue whose stage the player stands on, joined or not. Who may edit here is asked of this, never of Stage.
    public SharedStage? VenueHere { get; private set; }

    public bool IsClosedHere => StudioAccess.IsClosedTo(VenueHere);

    public bool IsBusy { get; private set; }

    public string? Notice { get; private set; }

    public long LatestOnLantern => latestOnLantern;

    public bool IsLive => live.IsConnected && heardFromTheRoom;

    public int? Audience { get; private set; }

    // What Lantern runs by itself on this stage, told only to those who may edit it.
    public AutomatedShow? Automation { get; private set; }

    public Performance Playing { get; private set; } = Performance.Nothing;

    public ServerClock Clock => live.Clock;

    public long? ServerTimeMs => live.ServerTimeMs;

    public bool IsEditingLive => IsLive && heldByTheRoom is not null && link.Settings.EditLive && Stage is { MayPublish: true };

    public Standing Standing =>
        Stage is { } stage ? SharedCopy.StandingOf(copy, stage.VenueId, latestOnLantern, hasLocalChanges) : Standing.NeverPublished;

    public void Dispose()
    {
        SendWhatIsLeft();
        framework.Update -= OnFrameworkUpdate;
        SaveTheCopy();
    }

    public void CheckAgain() => Ask(replacingLocalChanges: false);

    // A cue is fired or stopped only after any edit still waiting has been sent, so Lantern knows the cue as it now stands.
    public void Direct(Wire.Envelope request)
    {
        SendLiveEditsWhenDue(evenIfEarly: true);
        live.Send(request);
    }

    public void ReturnToThePublishedVersion()
    {
        if ((publishedMeanwhile ?? heldByTheRoom) is { } scene)
        {
            Take(scene, latestOnLantern);
            return;
        }

        Ask(replacingLocalChanges: true);
    }

    public void Publish()
    {
        if (Stage is not { MayPublish: true } stage || IsBusy)
        {
            return;
        }

        var scene = realiser.KeptToTheStage(realiser.Editor.Current);
        var leftOut = realiser.LeftOffTheStage(realiser.Editor.Current);
        if (realiser.Site?.WhyOverBudget(scene) is { } overBudget)
        {
            Notice = $"Not published: {overBudget}";
            return;
        }

        var outside = realiser.Site is null ? "outside the plot" : "outside the anchor's outline or too near a place it keeps clear of";
        var basedOn = latestOnLantern;
        (IsBusy, publishing) = (true, scene);
        link.Do(async (lantern, cancellation) =>
        {
            try
            {
                var revision = await lantern.PublishTableauAsync(stage.VenueId, stage.StageName, basedOn, TableauWire.ToBytes(scene), cancellation);
                arrivals.Enqueue(() => WhenStillOn(stage, () =>
                {
                    Remember(stage, revision, scene);
                    Notice = leftOut > 0
                        ? $"Published as revision {revision}. Left out {leftOut} {(leftOut == 1 ? "thing" : "things")} {outside}."
                        : $"Published as revision {revision}.";
                }));
            }
            catch (StaleTableauException stale)
            {
                arrivals.Enqueue(() => WhenStillOn(stage, () =>
                {
                    Notice = stale.Message;
                    Ask(replacingLocalChanges: false);
                }));
            }
            finally
            {
                arrivals.Enqueue(() => (IsBusy, publishing) = (false, null));
            }
        });
    }

    // Nothing from Lantern is acted on while the realiser is still reading the host's own scene in: it would be weighed
    // against an empty stage, and then the scene read in would land over it.
    private void OnFrameworkUpdate(IFramework _)
    {
        using var timed = FrameClock.Measure("Venue sharing");
        while (!realiser.IsOpening && arrivals.TryDequeue(out var arrival))
        {
            arrival();
        }

        var venueHere = SharedStage.Of(realiser.Stage, link.Here, link.Me, SitesHere());
        consent.Notice(venueHere, realiser.IsOnThePremises);
        VenueHere = venueHere;
        var standingOn = consent.IsJoined ? venueHere : null;
        if (standingOn != Stage)
        {
            SendWhatIsLeft();
        }

        KeepOnlyWhatThePlayerJoins(venueHere);
        HoldOnlyWhatThePlayerMay(venueHere);
        if (standingOn != Stage)
        {
            Arrive(standingOn);
        }

        if (Stage is not null && !WireOf(consent.Granted).Equals(accepting))
        {
            accepting = WireOf(consent.Granted);
            live.Grant(accepting);
        }

        // Edits Lantern hadn't stored may have been lost with the line, so what the host changed is counted from before them.
        if (!live.IsConnected)
        {
            if (heldByTheRoom is { } room && Stage is { MayPublish: true })
            {
                roomWhenTheLineDropped ??= unsaved.Before ?? room;
            }

            unsaved.Clear();
            (heldByTheRoom, heardFromTheRoom, Audience, consent.KeptBackByLantern, Automation) = (null, false, null, [], null);
        }

        while (!realiser.IsOpening && live.TryHear(out var envelope))
        {
            Hear(envelope);
        }

        if (Stage is { } stage && realiser.Editor.Revision != comparedRevision)
        {
            comparedRevision = realiser.Editor.Revision;
            hasLocalChanges = SharedCopy.HasLocalChanges(copy, stage.VenueId, realiser.Editor.Current);
        }

        SendWhenLiveIsTurnedOn();
        SendLiveEditsWhenDue();
        NoticeTheLine();
    }

    // Turning Live on sends whatever differs from the room, even work kept aside from a stage someone else changed meanwhile.
    private void SendWhenLiveIsTurnedOn()
    {
        var editLive = link.Settings.EditLive;
        if (editLive && !wasEditLive)
        {
            (waitAfterARefusal, comparedForLive) = (TimeSpan.Zero, (-1, null));
            sinceARefusal.Reset();
            if (IsLive && heldByTheRoom is null && publishedMeanwhile is { } room && Stage is { MayPublish: true } stage)
            {
                (copy, publishedMeanwhile) = (SharedCopy.Of(stage.VenueId, latestOnLantern, room), null);
                Follow(stage, room);
            }
        }

        wasEditLive = editLive;
    }

    // The last edit made before leaving goes out ahead of the line closing, while the editor still holds this stage.
    private void SendWhatIsLeft()
    {
        if (Stage is { } here && realiser.Stage?.Key == here.StageKey && !realiser.IsOpening)
        {
            SendLiveEditsWhenDue(evenIfEarly: true);
        }
    }

    // Kept venue scenes are read ahead for the ward, and a venue the player leaves or declines takes its own with it.
    private void KeepOnlyWhatThePlayerJoins(SharedStage? venueHere)
    {
        if (venueHere is null)
        {
            return;
        }

        if (PreloadTheWard() && venueHere.StageKey.IndexOf("-plot", StringComparison.Ordinal) is > 0 and var plot)
        {
            venues.PreloadTheWard(venueHere.StageKey[..plot]);
        }

        if (consent.Visit is { Attendance: Attendance.Left or Attendance.Declined } && forgottenVenue != venueHere.VenueId)
        {
            forgottenVenue = venueHere.VenueId;
            venues.Forget(venueHere.VenueId);
        }
        else if (consent.IsJoined)
        {
            forgottenVenue = null;
        }
    }

    // The editor is emptied before a closed stage is shown, on leaving it, and when consent is withdrawn. Nothing of it stays among the player's own scenes.
    private void HoldOnlyWhatThePlayerMay(SharedStage? venueHere)
    {
        var now = (StageKey: realiser.Stage?.Key, Holding: StudioAccess.HoldingAt(venueHere, consent.IsJoined));
        if (now == held)
        {
            return;
        }

        var before = held.StageKey == now.StageKey ? held.Holding : Holding.ThePlayersOwnScene;
        held = now;
        switch (StudioAccess.HandoverTo(before, now.Holding, venueHere is { MayPublish: true }))
        {
            case Handover.EmptyAndForgetWhatTheVenueLeft:
                ForgetWhatTheVenueLeft(venueHere);
                realiser.Borrow(Scene.Empty);
                break;
            case Handover.Empty:
                realiser.Borrow(Scene.Empty);
                break;
            case Handover.ReopenThePlayersOwn:
                realiser.ReopenThePlayersOwn();
                break;
            case Handover.KeepAsThePlayersOwn:
                realiser.KeepAsThePlayersOwn();
                break;
        }
    }

    // A sharing record of this venue beside a stored scene means the scene was taken from the venue, by an older version of the plugin.
    private void ForgetWhatTheVenueLeft(SharedStage? venueHere)
    {
        if (venueHere is { } venue && copies.Load(venue.StageKey)?.VenueId == venue.VenueId)
        {
            realiser.ForgetWhatIsStoredHere();
            copies.Save(venue.StageKey, null);
        }
    }

    private void NoticeTheLine()
    {
        if (IsLive)
        {
            wasLiveThisVisit = true;
            sinceTheLineDropped.Reset();
        }
        else if (!sinceTheLineDropped.IsRunning)
        {
            sinceTheLineDropped.Restart();
        }

        consent.IsCutOff = Stage is { MayPublish: false } && !IsLive && (!wasLiveThisVisit || sinceTheLineDropped.Elapsed > ShowOutlastsTheLineBy);
    }

    private static Wire.SceneKinds WireOf(Grants grants) => new()
    {
        Environment = grants.Environment,
        TimeWeather = grants.TimeAndWeather,
        Furnishings = grants.Furnishings,
        Lights = grants.Lights,
        Effects = grants.Effects,
        Flashing = grants.Flashing,
    };

    private static IReadOnlyList<SceneKind> KindsOf(Wire.SceneKinds kinds) =>
        [.. Grants.Kinds.Where(kind => Names(kinds, kind))];

    private static bool Names(Wire.SceneKinds kinds, SceneKind kind) => kind switch
    {
        SceneKind.Environment => kinds.Environment,
        SceneKind.TimeAndWeather => kinds.TimeWeather,
        SceneKind.Furnishings => kinds.Furnishings,
        SceneKind.Lights => kinds.Lights,
        SceneKind.Effects => kinds.Effects,
        SceneKind.Flashing => kinds.Flashing,
        _ => false,
    };

    // What a host changed while the line was down, or while they were away, is laid over the stage as it stands on their
    // return, and sent if they edit live.
    private bool SendWhatWaited(SharedStage stage, long revision, Scene shown)
    {
        if (roomWhenTheLineDropped is not { } before)
        {
            return false;
        }

        roomWhenTheLineDropped = null;
        var waiting = SceneOps.Between(before, realiser.Editor.Current);
        var merged = SceneOps.Apply(shown, waiting);
        if (waiting.Count == 0 || !stage.MayPublish || !SceneBudget.Admits(merged))
        {
            return false;
        }

        realiser.Editor.Receive(merged);
        Remember(stage, revision, shown);
        Notice = (link.Settings.EditLive, waiting.Count) switch
        {
            (true, 1) => "Sent the change you made while disconnected.",
            (true, var count) => $"Sent the {count} changes you made while disconnected.",
            (false, 1) => "Kept the change you made while disconnected. Publish or turn on Live to share it.",
            (false, var count) => $"Kept the {count} changes you made while disconnected. Publish or turn on Live to share them.",
        };
        return true;
    }

    private void Arrive(SharedStage? stage)
    {
        var isTheSamePlace = stage is not null && Stage is not null && stage.StageKey == Stage.StageKey && stage.VenueId == Stage.VenueId;
        if (!isTheSamePlace)
        {
            SaveTheCopy();
            RememberTheRoomOnLeaving();
        }

        Stage = stage;
        if (isTheSamePlace)
        {
            return;
        }

        copy = stage is null ? null : copies.Load(stage.StageKey);
        latestOnLantern = stage is not null && copy?.VenueId == stage.VenueId ? copy.Revision : 0;
        (publishedMeanwhile, heldByTheRoom, heardFromTheRoom, Notice, comparedRevision, Audience) = (null, null, false, null, -1, null);
        (wasLiveThisVisit, roomWhenTheLineDropped, consent.KeptBackByLantern) = (false, TheRoomWhenLeft(stage), []);
        (Playing, Automation, waitAfterARefusal, wasJustRefused, comparedForLive) = (Performance.Nothing, null, TimeSpan.Zero, false, (-1, null));
        unsaved.Clear();
        sinceARefusal.Reset();
        sinceTheLineDropped.Reset();
        if (stage is null)
        {
            live.Leave();
            return;
        }

        accepting = WireOf(consent.Granted);
        venues.Begin(stage);
        live.Attend(stage.VenueId, stage.StageName, accepting);
        Ask(replacingLocalChanges: false);
    }

    // A host who walks away and comes back counts what they changed meanwhile from the room as they left it.
    private void RememberTheRoomOnLeaving()
    {
        if (Stage is { MayPublish: true } left && (unsaved.Before ?? heldByTheRoom ?? roomWhenTheLineDropped) is { } room)
        {
            roomWhenLeft = (left.StageKey, left.VenueId, room);
        }
    }

    private Scene? TheRoomWhenLeft(SharedStage? stage) =>
        roomWhenLeft is { } left && stage is { MayPublish: true } && left.StageKey == stage.StageKey && left.VenueId == stage.VenueId ? left.Room : null;

    private void Ask(bool replacingLocalChanges)
    {
        if (Stage is not { MayPublish: true } stage)
        {
            return;
        }

        long? have = !replacingLocalChanges && copy?.VenueId == stage.VenueId ? copy.Revision : null;
        IsBusy = true;
        link.Do(async (lantern, cancellation) =>
        {
            try
            {
                var answer = await lantern.FetchTableauAsync(stage.VenueId, stage.StageName, have, cancellation);
                arrivals.Enqueue(() => WhenStillOn(stage, () => Receive(stage, answer, replacingLocalChanges)));
            }
            finally
            {
                arrivals.Enqueue(() => IsBusy = false);
            }
        });
    }

    private void WhenStillOn(SharedStage stage, Action then)
    {
        if (Stage is not null && Stage.StageKey == stage.StageKey && Stage.VenueId == stage.VenueId)
        {
            then();
        }
    }

    // The live room is ahead of what Lantern has stored, so once it has spoken a stored answer is old news.
    private void Receive(SharedStage stage, TableauAnswer answer, bool replacingLocalChanges)
    {
        if (heardFromTheRoom || answer.News == TableauNews.Unchanged)
        {
            return;
        }

        if (answer.News == TableauNews.NothingPublished)
        {
            (copy, latestOnLantern, publishedMeanwhile, comparedRevision) = (null, 0, null, -1);
            copies.Save(stage.StageKey, null);
            return;
        }

        if (TableauWire.FromBytes(answer.Document) is not { } published)
        {
            Notice = "This plugin version can't read the published scene. Check for a plugin update.";
            return;
        }

        Settle(stage, answer.Revision, published, replacingLocalChanges);
    }

    private bool Settle(SharedStage stage, long revision, Scene published, bool replacingLocalChanges)
    {
        var local = realiser.Editor.Current;
        if (ReferenceEquals(published, local) || SharedCopy.DigestOf(published) == SharedCopy.DigestOf(local))
        {
            roomWhenTheLineDropped = null;
            Remember(stage, revision, local);
            return true;
        }

        var changedHere = SharedCopy.HasLocalChanges(copy, stage.VenueId, local);
        var roomMovedOn = SharedCopy.HasLocalChanges(copy, stage.VenueId, published);
        switch (replacingLocalChanges ? Arrival.Adopt : SharedCopy.OnNewerRevision(stage.MayPublish, changedHere, roomMovedOn))
        {
            case Arrival.Adopt:
                Take(published, revision);
                return true;
            case Arrival.LayOver:
                Remember(stage, revision, published);
                return true;
        }

        (publishedMeanwhile, latestOnLantern) = (published, revision);
        return false;
    }

    // What the room holds, on arriving or when it is replaced whole. A host's own publish, heard before Lantern's answer to
    // it, is the room as they left it. Whatever they changed since is sent from there.
    private void TakeTheRoom(SharedStage stage, long revision, Scene shown)
    {
        if (SendWhatWaited(stage, revision, shown))
        {
            return;
        }

        if (publishing is { } sent && SharedCopy.DigestOf(sent) == SharedCopy.DigestOf(shown))
        {
            Remember(stage, revision, shown);
            return;
        }

        if (!Settle(stage, revision, shown, replacingLocalChanges: false))
        {
            heldByTheRoom = null;
            if (stage.MayPublish && link.Settings.EditLive)
            {
                Notice = "Someone else changed this stage while your changes waited, so yours aren't live. Publish to send them, or return to the published version.";
            }
        }
    }

    // Lantern refused an edit and sent the stage as it holds it. The host's scene is kept, not replaced, and offered again
    // after a wait that grows while it is still refused. The reason stays in view.
    private void TryAgainLater(SharedStage stage, long revision, Scene shown)
    {
        waitAfterARefusal = waitAfterARefusal == TimeSpan.Zero ? LiveLine.FirstWaitAfterARefusal : LiveLine.After(waitAfterARefusal);
        sinceARefusal.Restart();
        (latestOnLantern, publishedMeanwhile, comparedForLive) = (revision, null, (-1, null));
        Follow(stage, shown);
    }

    // The stage a snapshot shows: the kept copy when Lantern says it is still current, else what it sent, which is kept.
    private Scene? ShownBy(SharedStage stage, Wire.Snapshot snapshot)
    {
        using var timed = FrameClock.Measure("Reading a venue's scene");
        if (snapshot.Unchanged)
        {
            if (venues.Take(stage) is { } kept && kept.Digest == snapshot.Digest)
            {
                LastArrival = $"Revision {snapshot.Revision} kept on this computer: it hadn't changed";
                return kept.Scene;
            }

            venues.Forget(stage.VenueId);
            live.Leave();
            live.Attend(stage.VenueId, stage.StageName, accepting);
            return null;
        }

        var shown = TableauWire.FromWire(snapshot.Tableau ?? new Wire.Tableau());
        if (!SceneBudget.Admits(shown))
        {
            Notice = "This plugin version can't read the scene here. Check for a plugin update.";
            return null;
        }

        LastArrival = $"Revision {snapshot.Revision} downloaded ({snapshot.Tableau?.CalculateSize() ?? 0:N0} bytes) and kept for next time";
        venues.Keep(stage, snapshot.Digest, snapshot.Revision, snapshot.Tableau ?? new Wire.Tableau(), shown);
        return shown;
    }

    private void Hear(Wire.Envelope envelope)
    {
        if (Stage is not { } stage)
        {
            return;
        }

        // A refused edit is answered with the stage straight after, before anything else. A refused cue is not.
        var afterARefusal = wasJustRefused && !unsaved.AllStored;
        wasJustRefused = false;
        switch (envelope.BodyCase)
        {
            case Wire.Envelope.BodyOneofCase.Snapshot when IsOf(stage, envelope.Snapshot):
                heardFromTheRoom = true;
                Playing = CueWire.FromWire(envelope.Snapshot.Playing);
                if (ShownBy(stage, envelope.Snapshot) is not { } shown)
                {
                    return;
                }

                unsaved.Clear();
                if (afterARefusal && stage.MayPublish)
                {
                    TryAgainLater(stage, envelope.Snapshot.Revision, shown);
                }
                else
                {
                    TakeTheRoom(stage, envelope.Snapshot.Revision, shown);
                }

                break;

            case Wire.Envelope.BodyOneofCase.Playing:
                Playing = CueWire.FromWire(envelope.Playing);
                break;

            case Wire.Envelope.BodyOneofCase.Withheld:
                consent.KeptBackByLantern = KindsOf(envelope.Withheld);
                break;

            case Wire.Envelope.BodyOneofCase.Edited when heldByTheRoom is { } room:
                var before = realiser.Editor.Current;
                var after = SceneOps.Apply(before, envelope.Edited.Ops);
                realiser.Editor.Receive(after);
                Follow(stage, ReferenceEquals(before, room) ? after : SceneOps.Apply(room, envelope.Edited.Ops));
                break;

            case Wire.Envelope.BodyOneofCase.Edited when publishedMeanwhile is { } aside:
                publishedMeanwhile = SceneOps.Apply(aside, envelope.Edited.Ops);
                break;

            case Wire.Envelope.BodyOneofCase.Saved:
                latestOnLantern = envelope.Saved.Revision;
                unsaved.Stored(envelope.Saved.EditsStored);
                if (envelope.Saved.EditsStored > 0 && unsaved.AllStored && waitAfterARefusal > TimeSpan.Zero)
                {
                    (waitAfterARefusal, Notice) = (TimeSpan.Zero, null);
                    sinceARefusal.Reset();
                }

                if (heldByTheRoom is { } stored)
                {
                    copy = SharedCopy.Of(stage.VenueId, envelope.Saved.Revision, stored);
                    Record(stage);
                    (copyIsUnsaved, comparedRevision) = (false, -1);
                }

                break;

            case Wire.Envelope.BodyOneofCase.Audience:
                Audience = (int)envelope.Audience.People;
                break;

            case Wire.Envelope.BodyOneofCase.Automation:
                Automation = AutomatedShow.FromWire(envelope.Automation);
                break;

            case Wire.Envelope.BodyOneofCase.Refused:
                Notice = $"Lantern didn't accept a change: {envelope.Refused.Reason}.";
                wasJustRefused = true;
                break;
        }
    }

    private static bool IsOf(SharedStage stage, Wire.Snapshot snapshot) =>
        snapshot.Stage == stage.StageName && Guid.TryParse(snapshot.VenueId, out var venue) && venue == stage.VenueId;

    // A yard's dressing off its own land is never sent, as it is never published. Changes too many for one edit go a part
    // per edit, one edit at a time as usual, so Lantern never has to be asked to slow down.
    private void SendLiveEditsWhenDue(bool evenIfEarly = false)
    {
        if (!IsEditingLive
            || Stage is not { } stage
            || heldByTheRoom is not { } room
            || ReferenceEquals(room, realiser.Editor.Current)
            || (comparedForLive.Revision == realiser.Editor.Revision && ReferenceEquals(comparedForLive.Room, room))
            || (!evenIfEarly && sinceLastLiveEdit.Elapsed < BetweenLiveEdits)
            || (sinceARefusal.IsRunning && sinceARefusal.Elapsed < waitAfterARefusal))
        {
            return;
        }

        var current = realiser.KeptToTheStage(realiser.Editor.Current);
        var ops = SceneOps.Between(room, current);
        var part = SceneOps.FirstLiveEdit(ops);
        if (part.Count > 0)
        {
            var edit = new Wire.Edit { Sequence = unsaved.Sent(room) };
            edit.Ops.AddRange(part);
            live.Send(new Wire.Envelope { Edit = edit });
            sinceLastLiveEdit.Restart();
        }

        var isWhole = part.Count == ops.Count;
        Follow(stage, isWhole ? current : SceneOps.Apply(room, part));
        comparedForLive = isWhole ? (realiser.Editor.Revision, heldByTheRoom) : (-1, null);
    }

    // The room moved on, by our edit or someone else's. The revision changes only when Lantern stores it.
    private void Follow(SharedStage stage, Scene room)
    {
        heldByTheRoom = room;
        copy = SharedCopy.Of(stage.VenueId, copy?.VenueId == stage.VenueId ? copy.Revision : latestOnLantern, room);
        (copyIsUnsaved, comparedRevision) = (true, -1);
    }

    private void Take(Scene published, long revision)
    {
        if (Stage is not { } stage)
        {
            return;
        }

        // Nothing the host changed is left waiting to be laid over a stage they took as it is.
        roomWhenTheLineDropped = null;
        if (stage.MayPublish)
        {
            realiser.Editor.Open(published);
        }
        else
        {
            realiser.Borrow(published);
        }

        Remember(stage, revision, published);
        Notice = $"Showing revision {revision} from Lantern.";
    }

    private void Remember(SharedStage stage, long revision, Scene scene)
    {
        copy = SharedCopy.Of(stage.VenueId, revision, scene);
        Record(stage);
        (latestOnLantern, publishedMeanwhile, comparedRevision, copyIsUnsaved) = (revision, null, -1, false);
        if (IsLive)
        {
            heldByTheRoom = scene;
        }
    }

    private void SaveTheCopy()
    {
        if (copyIsUnsaved && Stage is { } stage)
        {
            Record(stage);
            copyIsUnsaved = false;
        }
    }

    // Only a host's sharing record is written down: a guest's would say a venue's scene had been on this computer.
    private void Record(SharedStage stage)
    {
        if (stage.MayPublish)
        {
            copies.Save(stage.StageKey, copy);
        }
    }
}
