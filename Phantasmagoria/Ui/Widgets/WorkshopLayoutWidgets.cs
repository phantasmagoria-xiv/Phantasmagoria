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
    private const int LongestSearch = 64;

    private string search = string.Empty;
    private string? asked;
    private WorkshopLayoutShelf? shelf;
    private string? problem;
    private bool asking;
    private Guid? fetching;
    private (WorkshopLayout Item, byte[] Document)? arrived;

    private string Plural => kind == WorkshopLayouts.Prefab ? "prefabs" : "scenes";

    public void Draw(string takeLabel, Action<WorkshopLayout, byte[]> take)
    {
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

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##workshop-search", $"Search {Plural} in the workshop", ref search, LongestSearch);
        if (!asking && search.Trim() != asked)
        {
            Ask(search.Trim());
        }

        if (problem is not null)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, problem, Palette.Caution);
        }

        if (shelf is not { } found)
        {
            Kit.Muted(asking ? "Looking…" : string.Empty);
            return;
        }

        if (found.Items.Count == 0)
        {
            Kit.MutedWrapped(asked is { Length: > 0 } ? $"No {Plural} match that." : $"Nobody's shared any {Plural} yet.");
            return;
        }

        using var list = ImRaii.Child("workshop-layouts", new System.Numerics.Vector2(0f, Kit.Scaled(180f)), true);
        if (!list)
        {
            return;
        }

        foreach (var item in found.Items)
        {
            DrawItem(item, takeLabel);
        }

        if (found.More)
        {
            Kit.Muted($"Showing {found.Items.Count} of {found.Total}. Search to narrow it down.");
        }
    }

    private void DrawItem(WorkshopLayout item, string takeLabel)
    {
        using var id = ImRaii.PushId(item.Id.ToString());
        var takeWidth = Kit.ButtonWidth(takeLabel);
        ImGui.TextUnformatted(item.Name);
        ImGui.SameLine(MathF.Max(ImGui.GetContentRegionAvail().X - takeWidth + ImGui.GetCursorPosX(), ImGui.GetCursorPosX()));
        var busy = fetching is not null ? "Wait for the last one to arrive." : null;
        if (Kit.Button(takeLabel, whyNot: busy))
        {
            Fetch(item);
        }

        var counts = WorkshopLayouts.Counts(item.Furnishings ?? 0, item.Lights ?? 0, item.Effects ?? 0, item.Zones ?? 0, item.Cues ?? 0);
        Kit.Muted($"by {item.Creator} · {counts}");
        var about = string.Join("\n", new[] { item.Description, item.Tags.Count > 0 ? $"Tags: {string.Join(", ", item.Tags)}" : string.Empty }.Where(line => line.Length > 0));
        if (about.Length > 0)
        {
            Kit.Tip(about);
        }

        ImGui.Separator();
    }

    private void Ask(string words)
    {
        (asked, asking) = (words, true);
        lantern.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                shelf = await client.BrowseLayoutsAsync(kind, words, 0, cancellation);
                problem = null;
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                problem = $"Couldn't search the workshop: {failure.Message}";
            }
            finally
            {
                asking = false;
            }
        });
    }

    private void Fetch(WorkshopLayout item)
    {
        fetching = item.Id;
        lantern.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                arrived = (item, await client.FetchLayoutAsync(item.Id, cancellation));
                problem = null;
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                problem = $"Couldn't fetch {item.Name}: {failure.Message}";
            }
            finally
            {
                fetching = null;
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
            Kit.MutedWrapped($"{Counted.Of(leaving.LeftOut, "item")} {Counted.WasOrWere(leaving.LeftOut)} made from the group's own pictures or models, so {(leaving.LeftOut == 1 ? "it's" : "they're")} shared plain or left out. Other venues can't see them.");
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
