using System.Globalization;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Core.Lantern;

public static class WorkshopKinds
{
    public const string Picture = "picture";
    public const string Model = "model";
    public const string Prefab = "prefab";
    public const string Scene = "scene";

    public static readonly IReadOnlyList<string> All = [Picture, Model, Prefab, Scene];

    public static string Plural(string? kind) => kind switch
    {
        Picture => "pictures",
        Model => "models",
        Prefab => "prefabs",
        Scene => "scenes",
        _ => "everything",
    };
}

// The orders Lantern sorts a search in, named as the website names them. Best match only means something with words to match.
public static class WorkshopSorts
{
    public const string Best = "best";
    public const string Popular = "popular";
    public const string Newest = "newest";
    public const string Updated = "updated";

    public static IReadOnlyList<string> Offered(bool hasWords) => hasWords ? [Best, Popular, Newest, Updated] : [Popular, Newest, Updated];

    public static string NameOf(string sort) => sort switch
    {
        Best => "Best match",
        Newest => "Newest",
        Updated => "Recently updated",
        _ => "Most used",
    };
}

// A workshop search as the player has narrowed it. No sort leaves Lantern to choose: best match with words, most used without.
public sealed record WorkshopQuery(string Words = "", string? Kind = null, IReadOnlyList<string>? Tags = null, string? Sort = null, int Page = 0)
{
    public const int MostTags = 8;

    public IReadOnlyList<string> Chosen => Tags ?? [];

    public bool IsNarrowed => Words.Length > 0 || Chosen.Count > 0;

    // A sort that needs words is dropped once the words are gone.
    public string? SortAsked => Sort == WorkshopSorts.Best && Words.Length == 0 ? null : Sort;

    // The address Lantern reads it from, leaving out what is not asked. Two queries asking the same thing have the same address.
    public string Address()
    {
        var parts = new List<string> { $"search={Uri.EscapeDataString(Words)}", $"page={Page.ToString(CultureInfo.InvariantCulture)}" };
        if (Kind is { } kind)
        {
            parts.Add($"kind={kind}");
        }

        if (Chosen.Count > 0)
        {
            parts.Add($"tag={Uri.EscapeDataString(string.Join(',', Chosen))}");
        }

        if (SortAsked is { } sort)
        {
            parts.Add($"sort={sort}");
        }

        return $"workshop?{string.Join('&', parts)}";
    }

    // A tag clicked once narrows the search to it, and clicked again lets it go. A different search starts from its first page.
    public WorkshopQuery Toggled(string tag) => this with
    {
        Tags = Chosen.Contains(tag) ? [.. Chosen.Where(each => each != tag)] : Chosen.Count >= MostTags ? Chosen : [.. Chosen, tag],
        Page = 0,
    };
}

// What was typed, once it has stood still for a moment, so a search goes out when the typing stops rather than at every key.
// What is there at the first look counts at once.
public sealed class TypingPause(TimeSpan wait)
{
    private string? last;
    private DateTimeOffset changedAt;
    private string settled = string.Empty;

    public string Settled(string typed, DateTimeOffset now)
    {
        if (last is null)
        {
            (last, settled) = (typed, typed);
        }
        else if (typed != last)
        {
            (last, changedAt) = (typed, now);
        }
        else if (typed != settled && now - changedAt >= wait)
        {
            settled = typed;
        }

        return settled;
    }

    // Text put in the box for the player, such as a cleared search, counts at once.
    public void Now(string typed) => (last, settled) = (typed, typed);
}

public static class WorkshopWords
{
    // A line about what it is, worded as the website words it.
    public static string Describe(WorkshopListing item)
    {
        if (item.IsLayout)
        {
            var counts = WorkshopLayouts.Counts(item.Furnishings ?? 0, item.Lights ?? 0, item.Effects ?? 0, item.Zones ?? 0, item.Cues ?? 0);
            return $"{(item.Kind == WorkshopKinds.Prefab ? "Prefab" : "Scene")}, {counts}";
        }

        var shape = Shape(item);
        var versions = item.Versions is { Count: > 1 } held ? $" · version {held.Count}" : string.Empty;
        var venues = item.Subscribers == 1 ? "1 venue" : $"{Number(item.Subscribers)} venues";
        return $"{shape}{versions} · {venues}";
    }

    // What a picture or model is, without how many venues use it.
    public static string Shape(WorkshopListing item) => item.Kind == WorkshopKinds.Model
        ? $"Model, {Number(item.Triangles ?? 0)} triangles{(item.Frames > 1 ? $", {item.Frames} shapes in a loop" : string.Empty)}"
        : $"Picture, {item.Width ?? 0} × {item.Height ?? 0}{(item.Frames > 1 ? $", moving, {item.Frames} frames" : string.Empty)}";

    public static string Results(WorkshopFound found, string words) =>
        $"{(found.Total == 1 ? "1 result" : $"{Number(found.Total)} results")}{(words.Length > 0 ? $" for “{words}”" : string.Empty)}";

    private static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
