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
        framework.Update += OnFrameworkUpdate;
    }

    public SharedStage? Stage { get; private set; }

    public Func<bool> PreloadTheWard { get; set; } = () => true;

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

        var scene = realiser.Land is { } land ? land.KeptTo(realiser.Editor.Current) : realiser.Editor.Current;
        var leftOut = realiser.Land is { } yard ? yard.OffTheLand(realiser.Editor.Current).Count() : 0;
        var basedOn = latestOnLantern;
        IsBusy = true;
        link.Do(async (lantern, cancellation) =>
        {
            try
            {
                var revision = await lantern.PublishTableauAsync(stage.VenueId, stage.StageName, basedOn, TableauWire.ToBytes(scene), cancellation);
                arrivals.Enqueue(() => WhenStillOn(stage, () =>
                {
                    Remember(stage, revision, scene);
                    Notice = leftOut > 0
                        ? $"Published as revision {revision}. Left out {leftOut} {(leftOut == 1 ? "thing" : "things")} outside the plot."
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
                arrivals.Enqueue(() => IsBusy = false);
            }
        });
    }

    private void OnFrameworkUpdate(IFramework _)
    {
        using var timed = FrameClock.Measure("Venue sharing");
        while (arrivals.TryDequeue(out var arrival))
        {
            arrival();
        }

        var venueHere = SharedStage.Of(realiser.Stage, link.Here, link.Me);
        consent.Notice(venueHere, realiser.IsOnThePremises);
        VenueHere = venueHere;
        KeepOnlyWhatThePlayerJoins(venueHere);
        HoldOnlyWhatThePlayerMay(venueHere);
        var standingOn = consent.IsJoined ? venueHere : null;
        if (standingOn != Stage)
        {
            Arrive(standingOn);
        }

        if (Stage is not null && !WireOf(consent.Book.Grants).Equals(accepting))
        {
            accepting = WireOf(consent.Book.Grants);
            live.Grant(accepting);
        }

        if (!live.IsConnected)
        {
            if (heldByTheRoom is { } room && link.Settings.EditLive && Stage is { MayPublish: true })
            {
                roomWhenTheLineDropped ??= room;
            }

            (heldByTheRoom, heardFromTheRoom, Audience, consent.KeptBackByLantern, Automation) = (null, false, null, [], null);
        }

        while (live.TryHear(out var envelope))
        {
            Hear(envelope);
        }

        if (Stage is { } stage && realiser.Editor.Revision != comparedRevision)
        {
            comparedRevision = realiser.Editor.Revision;
            hasLocalChanges = SharedCopy.HasLocalChanges(copy, stage.VenueId, realiser.Editor.Current);
        }

        SendLiveEditsWhenDue();
        NoticeTheLine();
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

    // What a host changed while the line was down is laid over the stage as it stands on their return, and sent.
    private bool SendWhatWaited(SharedStage stage, long revision, Scene shown)
    {
        if (roomWhenTheLineDropped is not { } before)
        {
            return false;
        }

        roomWhenTheLineDropped = null;
        var waiting = SceneOps.Between(before, realiser.Editor.Current);
        var merged = SceneOps.Apply(shown, waiting);
        if (waiting.Count == 0 || !link.Settings.EditLive || !stage.MayPublish || !SceneBudget.Admits(merged))
        {
            return false;
        }

        realiser.Editor.Receive(merged);
        (heldByTheRoom, latestOnLantern, publishedMeanwhile) = (shown, revision, null);
        Notice = waiting.Count == 1 ? "Sent the change you made while disconnected." : $"Sent the {waiting.Count} changes you made while disconnected.";
        return true;
    }

    private void Arrive(SharedStage? stage)
    {
        var isTheSamePlace = stage is not null && Stage is not null && stage.StageKey == Stage.StageKey && stage.VenueId == Stage.VenueId;
        if (!isTheSamePlace)
        {
            SaveTheCopy();
        }

        Stage = stage;
        if (isTheSamePlace)
        {
            return;
        }

        copy = stage is null ? null : copies.Load(stage.StageKey);
        latestOnLantern = stage is not null && copy?.VenueId == stage.VenueId ? copy.Revision : 0;
        (publishedMeanwhile, heldByTheRoom, heardFromTheRoom, Notice, comparedRevision, Audience) = (null, null, false, null, -1, null);
        (wasLiveThisVisit, roomWhenTheLineDropped, consent.KeptBackByLantern) = (false, null, []);
        (Playing, Automation) = (Performance.Nothing, null);
        sinceTheLineDropped.Reset();
        if (stage is null)
        {
            live.Leave();
            return;
        }

        accepting = WireOf(consent.Book.Grants);
        venues.Begin(stage);
        live.Attend(stage.VenueId, stage.StageName, accepting);
        Ask(replacingLocalChanges: false);
    }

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
            Remember(stage, revision, local);
            return true;
        }

        var changedHere = SharedCopy.HasLocalChanges(copy, stage.VenueId, local);
        if (replacingLocalChanges || SharedCopy.OnNewerRevision(stage.MayPublish, changedHere) == Arrival.Adopt)
        {
            Take(published, revision);
            return true;
        }

        (publishedMeanwhile, latestOnLantern) = (published, revision);
        return false;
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

        switch (envelope.BodyCase)
        {
            case Wire.Envelope.BodyOneofCase.Snapshot when IsOf(stage, envelope.Snapshot):
                heardFromTheRoom = true;
                Playing = CueWire.FromWire(envelope.Snapshot.Playing);
                if (ShownBy(stage, envelope.Snapshot) is not { } shown)
                {
                    return;
                }

                if (!SendWhatWaited(stage, envelope.Snapshot.Revision, shown))
                {
                    heldByTheRoom = Settle(stage, envelope.Snapshot.Revision, shown, replacingLocalChanges: false) ? realiser.Editor.Current : null;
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
                break;
        }
    }

    private static bool IsOf(SharedStage stage, Wire.Snapshot snapshot) =>
        snapshot.Stage == stage.StageName && Guid.TryParse(snapshot.VenueId, out var venue) && venue == stage.VenueId;

    private void SendLiveEditsWhenDue(bool evenIfEarly = false)
    {
        if (!IsEditingLive
            || Stage is not { } stage
            || heldByTheRoom is not { } room
            || ReferenceEquals(room, realiser.Editor.Current)
            || (!evenIfEarly && sinceLastLiveEdit.Elapsed < BetweenLiveEdits))
        {
            return;
        }

        var current = realiser.Editor.Current;
        var ops = SceneOps.Between(room, current);
        if (ops.Count > 0)
        {
            var edit = new Wire.Edit();
            edit.Ops.AddRange(ops);
            live.Send(new Wire.Envelope { Edit = edit });
            sinceLastLiveEdit.Restart();
        }

        Follow(stage, current);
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
