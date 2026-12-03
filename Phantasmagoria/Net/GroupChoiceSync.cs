using System.Collections.Concurrent;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Net;

// Keeps the player's pauses and groups' own grants the same on every device of the account. Lantern's copy is read
// after each refresh of the account. A choice made here goes to Lantern at once, or once the device is linked.
// Answers are applied on the framework thread, which alone changes the consent book.
internal sealed class GroupChoiceSync : IDisposable
{
    private readonly IFramework framework;
    private readonly LanternLink link;
    private readonly ConsentGate consent;
    private readonly ConcurrentQueue<(Guid TroupeId, GroupChoice Choice)> sent = new();
    private IReadOnlyList<GroupChoiceOnLantern>? fetched;
    private Me? readFor;
    private volatile bool isAsking;

    public GroupChoiceSync(IFramework framework, LanternLink link, ConsentGate consent)
    {
        this.framework = framework;
        this.link = link;
        this.consent = consent;
        consent.GroupChosen += Send;
        framework.Update += KeepCurrent;
    }

    public void Dispose()
    {
        framework.Update -= KeepCurrent;
        consent.GroupChosen -= Send;
    }

    private void KeepCurrent(IFramework _)
    {
        while (sent.TryDequeue(out var answered))
        {
            consent.GroupChoiceSent(answered.TroupeId, answered.Choice);
        }

        if (Interlocked.Exchange(ref fetched, null) is { } onLantern)
        {
            consent.TakeGroupChoices(onLantern);
            foreach (var troupeId in consent.Book.UnsentGroups)
            {
                Send(troupeId, consent.Book.ChoiceAbout(troupeId));
            }
        }

        if (link.State != LinkState.Linked || link.Me is not { } me || ReferenceEquals(me, readFor) || isAsking)
        {
            return;
        }

        (readFor, isAsking) = (me, true);
        link.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                Volatile.Write(ref fetched, await client.ListGroupChoicesAsync(cancellation));
            }
            finally
            {
                isAsking = false;
            }
        });
    }

    // Unlinked, the choice waits in the consent book and goes with the first read after linking.
    private void Send(Guid troupeId, GroupChoice choice)
    {
        if (link.State != LinkState.Linked)
        {
            return;
        }

        link.DoQuietly(async (client, cancellation) =>
        {
            await client.ChooseAboutGroupAsync(GroupChoices.ToLantern(troupeId, choice), cancellation);
            sent.Enqueue((troupeId, choice));
        });
    }
}
