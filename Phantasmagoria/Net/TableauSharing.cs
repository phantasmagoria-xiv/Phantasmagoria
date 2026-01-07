using System.Collections.Concurrent;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Net;

// Keeps the stage the player stands on in step with what its venue's hosts published on Lantern.
// Lantern is asked once on arrival; after that only when the player asks or publishes.
internal sealed class TableauSharing : IDisposable
{
    private readonly IFramework framework;
    private readonly LanternLink link;
    private readonly SceneRealiser realiser;
    private readonly SharedCopyStore copies;
    private readonly ConcurrentQueue<Action> arrivals = new();
    private SharedCopy? copy;
    private Scene? publishedMeanwhile;
    private long latestOnLantern;
    private int comparedRevision = -1;
    private bool hasLocalChanges;

    public TableauSharing(IFramework framework, LanternLink link, SceneRealiser realiser, SharedCopyStore copies)
    {
        this.framework = framework;
        this.link = link;
        this.realiser = realiser;
        this.copies = copies;
        framework.Update += OnFrameworkUpdate;
    }

    public SharedStage? Stage { get; private set; }

    public bool IsBusy { get; private set; }

    public string? Notice { get; private set; }

    public long LatestOnLantern => latestOnLantern;

    public Standing Standing =>
        Stage is { } stage ? SharedCopy.StandingOf(copy, stage.VenueId, latestOnLantern, hasLocalChanges) : Standing.NeverPublished;

    public void Dispose() => framework.Update -= OnFrameworkUpdate;

    public void CheckAgain() => Ask(replacingLocalChanges: false);

    public void ReturnToThePublishedVersion()
    {
        if (publishedMeanwhile is { } scene)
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

        var scene = realiser.Editor.Current;
        var basedOn = latestOnLantern;
        IsBusy = true;
        link.Do(async (lantern, cancellation) =>
        {
            try
            {
                var revision = await lantern.PublishTableauAsync(stage.VenueId, stage.StageName, basedOn, TableauWire.ToBytes(scene), cancellation);
                arrivals.Enqueue(() => WhenStillOn(stage, () => Remember(stage, revision, scene, $"Published as revision {revision}.")));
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
        while (arrivals.TryDequeue(out var arrival))
        {
            arrival();
        }

        var standingOn = SharedStage.Of(realiser.Stage, link.Here, link.Me);
        if (standingOn != Stage)
        {
            Arrive(standingOn);
        }

        if (Stage is { } stage && realiser.Editor.Revision != comparedRevision)
        {
            comparedRevision = realiser.Editor.Revision;
            hasLocalChanges = SharedCopy.HasLocalChanges(copy, stage.VenueId, realiser.Editor.Current);
        }
    }

    private void Arrive(SharedStage? stage)
    {
        var isTheSamePlace = stage is not null && Stage is not null && stage.StageKey == Stage.StageKey && stage.VenueId == Stage.VenueId;
        Stage = stage;
        if (isTheSamePlace)
        {
            return;
        }

        copy = stage is null ? null : copies.Load(stage.StageKey);
        latestOnLantern = stage is not null && copy?.VenueId == stage.VenueId ? copy.Revision : 0;
        (publishedMeanwhile, Notice, comparedRevision) = (null, null, -1);
        Ask(replacingLocalChanges: false);
    }

    private void Ask(bool replacingLocalChanges)
    {
        if (Stage is not { } stage)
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

    private void Receive(SharedStage stage, TableauAnswer answer, bool replacingLocalChanges)
    {
        switch (answer.News)
        {
            case TableauNews.Unchanged:
                return;
            case TableauNews.NothingPublished:
                (copy, latestOnLantern, publishedMeanwhile) = (null, 0, null);
                copies.Save(stage.StageKey, null);
                comparedRevision = -1;
                return;
        }

        if (TableauWire.FromBytes(answer.Document) is not { } published)
        {
            Notice = "The published version of this stage could not be read by this version of the plugin.";
            return;
        }

        var local = realiser.Editor.Current;
        if (SharedCopy.DigestOf(published) == SharedCopy.DigestOf(local))
        {
            Remember(stage, answer.Revision, local, null);
            return;
        }

        var changedHere = SharedCopy.HasLocalChanges(copy, stage.VenueId, local);
        if (replacingLocalChanges || SharedCopy.OnNewerRevision(stage.MayPublish, changedHere) == Arrival.Adopt)
        {
            Take(published, answer.Revision);
            return;
        }

        (publishedMeanwhile, latestOnLantern) = (published, answer.Revision);
    }

    private void Take(Scene published, long revision)
    {
        if (Stage is not { } stage)
        {
            return;
        }

        realiser.Editor.Open(published);
        Remember(stage, revision, published, $"Showing revision {revision} from Lantern.");
    }

    private void Remember(SharedStage stage, long revision, Scene scene, string? notice)
    {
        copy = SharedCopy.Of(stage.VenueId, revision, scene);
        copies.Save(stage.StageKey, copy);
        (latestOnLantern, publishedMeanwhile, comparedRevision) = (revision, null, -1);
        Notice = notice ?? Notice;
    }
}
