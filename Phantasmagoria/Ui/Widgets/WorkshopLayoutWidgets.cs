using System.Collections.Concurrent;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

// Prefabs or scenes other people shared in the workshop, searched from the Studio. What is taken arrives on the next frame,
// so the panel changes the scene on the game's own thread.
internal sealed class WorkshopLayoutBrowser(LanternLink lantern, string kind)
{
    private readonly WorkshopBrowsing browsing = new(lantern, kind);
    private readonly ConcurrentQueue<Action> answered = new();
    private volatile bool fetching;
    private string? problem;
    private (WorkshopListing Item, byte[] Document)? arrived;

    private string Plural => WorkshopKinds.Plural(kind);

    public void Draw(string takeLabel, Action<WorkshopListing, byte[]> take)
    {
        while (answered.TryDequeue(out var answer))
        {
            answer();
        }

        if (arrived is { } ready)
        {
            arrived = null;
            take(ready.Item, ready.Document);
        }

        if (lantern.State != LinkState.Linked)
        {
            Kit.MutedWrapped($"Link this device in Settings to browse {Plural}.");
            return;
        }

        browsing.Follow();
        browsing.DrawSearch($"Search {Plural}");
        browsing.DrawTags();
        if (problem is not null)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, problem, Palette.Caution);
        }

        if (!browsing.DrawStatus() || browsing.Found is not { } found)
        {
            return;
        }

        using var list = ImRaii.Child("workshop-layouts", new System.Numerics.Vector2(0f, Kit.Scaled(220f)), true);
        if (!list)
        {
            return;
        }

        if (browsing.TakeArrival())
        {
            ImGui.SetScrollY(0f);
        }

        foreach (var item in found.Items)
        {
            DrawItem(item, takeLabel);
        }

        browsing.DrawPaging();
    }

    private void DrawItem(WorkshopListing item, string takeLabel)
    {
        using var id = ImRaii.PushId(item.Id.ToString());
        var takeWidth = Kit.ButtonWidth(takeLabel);
        ImGui.TextUnformatted(item.Name);
        ImGui.SameLine(MathF.Max(ImGui.GetContentRegionAvail().X - takeWidth + ImGui.GetCursorPosX(), ImGui.GetCursorPosX()));
        if (Kit.Button(takeLabel, whyNot: fetching ? "Fetching…" : null))
        {
            Fetch(item);
        }

        Kit.Muted($"by {item.Creator} · {WorkshopWords.Describe(item)}");
        if (item.Description.Length > 0)
        {
            Kit.Tip(item.Description);
        }

        browsing.DrawTagsOf(item.Tags);
        ImGui.Separator();
    }

    private void Fetch(WorkshopListing item)
    {
        (fetching, problem) = (true, null);
        lantern.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                var document = await client.FetchLayoutAsync(item.Id, cancellation);
                answered.Enqueue(() => arrived = (item, document));
            }
            catch (Exception failure) when (failure is not OperationCanceledException || !cancellation.IsCancellationRequested)
            {
                answered.Enqueue(() => problem = $"Couldn't fetch {item.Name}: {failure.Message}");
            }
            finally
            {
                fetching = false;
            }
        });
    }
}

// Shares a prefab or the whole scene in the workshop, under a name, a description and tags.
internal sealed class WorkshopLayoutSharer(LanternLink lantern, string kind)
{
    private const int LongestName = 60;
    private const int LongestDescription = 500;
    private const int LongestTags = 200;

    private string name = string.Empty;
    private string description = string.Empty;
    private string tags = string.Empty;
    private bool rights;
    private bool sending;
    private string? outcome;
    private bool outcomeIsBad;

    public void Draw(string suggestedName, Shareable? shareable, string? whyNot)
    {
        if (lantern.State != LinkState.Linked)
        {
            Kit.MutedWrapped("Link this device in Settings to share.");
            return;
        }

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##share-name", suggestedName.Length > 0 ? suggestedName : "a name", ref name, LongestName * 4);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##share-description", "what it is, optional", ref description, LongestDescription * 4);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##share-tags", "tags, comma-separated, optional", ref tags, LongestTags);
        ImGui.Checkbox("I made this or may share it", ref rights);

        if (shareable is { LeftOut: > 0 } leaving)
        {
            Kit.MutedWrapped($"{Counted.Of(leaving.LeftOut, "item")} with the group's own pictures or models: shared plain or left out.");
        }

        var chosenName = name.Trim().Length > 0 ? name.Trim() : suggestedName.Trim();
        var refusal = whyNot
            ?? (shareable is null || shareable.IsEmpty ? "Nothing to share." : null)
            ?? (chosenName.Length == 0 ? "Give it a name." : null)
            ?? (!rights ? "Tick the rights box first." : null)
            ?? (sending ? "Sending…" : null);
        if (Kit.IconTextButton(FontAwesomeIcon.Upload, "Share in the workshop", "Public to Lantern users. Edit or withdraw it on the website.", refusal) && shareable is not null)
        {
            Share(chosenName, shareable);
        }

        if (outcome is not null)
        {
            Kit.Notice(outcomeIsBad ? FontAwesomeIcon.ExclamationTriangle : FontAwesomeIcon.CheckCircle, outcome, outcomeIsBad ? Palette.Caution : Palette.Accent);
        }
    }

    private void Share(string chosenName, Shareable shareable)
    {
        var (document, words, labels) = (TableauWireBytes(shareable), description.Trim(), tags.Split(',').Select(tag => tag.Trim()).Where(tag => tag.Length > 0).ToArray());
        sending = true;
        lantern.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                await client.ShareLayoutAsync(kind, chosenName, words, labels, document, cancellation);
                (outcome, outcomeIsBad) = ($"Shared {chosenName}.", false);
                (name, description, tags, rights) = (string.Empty, string.Empty, string.Empty, false);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                (outcome, outcomeIsBad) = ($"Not shared: {failure.Message}", true);
            }
            finally
            {
                sending = false;
            }
        });
    }

    private static byte[] TableauWireBytes(Shareable shareable) => Core.Scenes.TableauWire.ToBytes(shareable.Scene);
}
