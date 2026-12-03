using System.Collections.Concurrent;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

// A search of the workshop as the website has it: words, a sort, tags to narrow it by and a page at a time. A search goes
// out once the typing stops, and what Lantern answers comes back to the frame. A kind given here is the only one searched.
internal sealed class WorkshopBrowsing(LanternLink lantern, string? onlyKind = null)
{
    private const int LongestSearch = 64;
    private const int TagsOffered = 12;
    private const float SortWidth = 140f;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(400);

    private readonly ConcurrentQueue<Action> answered = new();
    private readonly TypingPause pause = new(Pause);
    private string typed = string.Empty;
    private WorkshopQuery query = new(Kind: onlyKind);
    private string? asked;
    private volatile bool asking;
    private WorkshopFound? found;
    private WorkshopQuery? foundFor;
    private string? problem;
    private bool arrived;

    public WorkshopFound? Found => found;

    public bool IsAsking => asking;

    // True once after a different page arrives, not the same one asked again, so the list can go back to its top.
    public bool TakeArrival()
    {
        var was = arrived;
        arrived = false;
        return was;
    }

    // Called every frame the search is drawn: takes in what Lantern answered, and asks again when the search has changed.
    public void Follow()
    {
        while (answered.TryDequeue(out var answer))
        {
            answer();
        }

        var words = pause.Settled(typed.Trim(), DateTimeOffset.UtcNow);
        if (words != query.Words)
        {
            query = query with { Words = words, Page = 0 };
        }

        if (!asking && query.Address() != asked)
        {
            Ask(query);
        }
    }

    // Asked again after something changed what it would find, such as a save to a shelf.
    public void AskAgain() => asked = null;

    public void DrawSearch(string hint)
    {
        var sort = query.SortAsked ?? (query.Words.Length > 0 ? WorkshopSorts.Best : WorkshopSorts.Popular);
        var sortWidth = Kit.Scaled(SortWidth);
        var beside = Kit.FieldBeside(sortWidth + ImGui.GetStyle().ItemSpacing.X);
        ImGui.InputTextWithHint("##workshop-search", hint, ref typed, LongestSearch);
        Kit.Tip("Part words work (neo finds neon).\ntag:neon, by:name, \"a phrase\", -word.");
        Kit.BesideOrBelow(beside);
        ImGui.SetNextItemWidth(beside ? sortWidth : -float.Epsilon);
        using var combo = ImRaii.Combo("##workshop-sort", WorkshopSorts.NameOf(sort));
        if (!combo)
        {
            return;
        }

        foreach (var offered in WorkshopSorts.Offered(query.Words.Length > 0))
        {
            if (ImGui.Selectable(WorkshopSorts.NameOf(offered), offered == sort))
            {
                query = query with { Sort = offered, Page = 0 };
            }
        }
    }

    // Everything, or one kind, with how many of each the search finds.
    public void DrawKinds()
    {
        var counted = found is { CloseMatches: false } shelf ? shelf : null;
        (string? Kind, string Label, long? Count)[] kinds =
        [
            (null, "Everything", counted is null ? null : counted.Pictures + counted.Models + counted.Prefabs + counted.Scenes),
            (WorkshopKinds.Picture, "Pictures", counted?.Pictures),
            (WorkshopKinds.Model, "Models", counted?.Models),
            (WorkshopKinds.Prefab, "Prefabs", counted?.Prefabs),
            (WorkshopKinds.Scene, "Scenes", counted?.Scenes),
        ];
        for (var index = 0; index < kinds.Length; index++)
        {
            var (kind, label, count) = kinds[index];
            var shown = count is { } many ? $"{label} {many}" : label;
            if (index > 0)
            {
                Kit.NextInRow(ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(shown).X);
            }

            if (ImGui.RadioButton($"{shown}##kind-{label}", query.Kind == kind))
            {
                query = query with { Kind = kind, Page = 0 };
            }
        }
    }

    // The tags the search is narrowed to, each to let go of, then the ones most used in what it finds.
    public void DrawTags()
    {
        var first = true;
        foreach (var tag in query.Chosen)
        {
            Chip($"× {tag}", tag, true, "Remove this tag filter.", ref first);
        }

        if (query.Chosen.Count >= WorkshopQuery.MostTags)
        {
            return;
        }

        foreach (var offered in (found?.Tags ?? []).Where(each => !query.Chosen.Contains(each.Tag)).Take(TagsOffered))
        {
            Chip($"{offered.Tag} {offered.Items}", offered.Tag, false, "Filter by this tag.", ref first);
        }

        if (!first)
        {
            ImGui.Spacing();
        }
    }

    // An item's own tags. Clicking one narrows the search to it.
    public void DrawTagsOf(IReadOnlyList<string> tags)
    {
        var first = true;
        foreach (var tag in tags)
        {
            var chosen = query.Chosen.Contains(tag);
            Chip(tag, tag, chosen, chosen ? "Remove this tag filter." : "Filter by this tag.", ref first);
        }
    }

    // A failed search says why and offers to try again. A search that found nothing says so. True when there is a list to draw.
    public bool DrawStatus()
    {
        if (problem is not null)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, problem, Palette.Caution);
            if (Kit.IconTextButton(FontAwesomeIcon.Redo, "Try again", null, asking ? "Looking…" : null))
            {
                AskAgain();
            }

            return false;
        }

        if (found is not { } shelf || foundFor is not { } searched)
        {
            Kit.Muted("Looking…");
            return false;
        }

        if (shelf.Items.Count == 0)
        {
            if (searched.IsNarrowed)
            {
                Kit.MutedWrapped("Nothing matches.");
                if (Kit.Button("Clear the search"))
                {
                    (typed, query) = (string.Empty, new WorkshopQuery(Kind: query.Kind, Sort: query.Sort));
                    pause.Now(typed);
                }
            }
            else
            {
                Kit.MutedWrapped(searched.Kind is { } kind ? $"Nobody's shared any {WorkshopKinds.Plural(kind)} yet." : "Nobody's shared anything yet.");
            }

            return false;
        }

        Kit.Muted(shelf.CloseMatches
            ? $"No exact match for “{searched.Words}”. Closest:"
            : WorkshopWords.Results(shelf, searched.Words));
        return true;
    }

    public void DrawPaging()
    {
        if (found is not { } shelf || foundFor is not { } searched || (searched.Page == 0 && !shelf.More))
        {
            return;
        }

        var busy = asking ? "Looking…" : null;
        if (Kit.IconTextButton(FontAwesomeIcon.ChevronLeft, "Previous", whyNot: busy ?? (searched.Page == 0 ? "First page." : null)))
        {
            query = query with { Page = searched.Page - 1 };
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Palette.Muted, $"Page {searched.Page + 1}");
        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.ChevronRight, "Next", whyNot: busy ?? (!shelf.More ? "Last page." : null)))
        {
            query = query with { Page = searched.Page + 1 };
        }
    }

    private void Chip(string text, string tag, bool lit, string tip, ref bool first)
    {
        if (!first)
        {
            Kit.NextInRow(Kit.PillWidth(text));
        }

        first = false;
        if (Kit.Pill($"{text}##tag-{tag}", lit ? Palette.Base : Palette.Text, lit ? Palette.Accent : Palette.Lifted, tip))
        {
            query = query.Toggled(tag);
        }
    }

    private void Ask(WorkshopQuery wanted)
    {
        (asked, asking) = (wanted.Address(), true);
        lantern.DoQuietly(async (client, cancellation) =>
        {
            try
            {
                var answer = await client.BrowseAsync(wanted, cancellation);
                answered.Enqueue(() => (found, foundFor, problem, arrived) = (answer, wanted, null, foundFor?.Address() != wanted.Address()));
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                answered.Enqueue(() => (found, foundFor, problem) = (null, null, "Couldn't search: Lantern timed out."));
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                answered.Enqueue(() => (found, foundFor, problem) = (null, null, $"Couldn't search: {failure.Message}"));
            }
            finally
            {
                asking = false;
            }
        });
    }
}
