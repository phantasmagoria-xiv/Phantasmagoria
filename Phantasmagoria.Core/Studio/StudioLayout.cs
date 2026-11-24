using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Phantasmagoria.Core.Macros;

namespace Phantasmagoria.Core.Studio;

// How the player left the studio arranged: the workspace in use and where each workspace's dividers stand, which panels float
// as windows of their own, the snapping steps, what they keep to themselves about each stage's outline, and which layout
// the Studio wears: one for all of it, and any workspace may have its own. What World-first keeps for itself rides along.
public sealed record StudioLayout(
    ImmutableSortedSet<string> Floating,
    Snapping Snapping,
    ImmutableSortedDictionary<string, StageOutline>? Outlines = null,
    Workspace Workspace = Workspace.Build,
    ImmutableSortedDictionary<string, WorkspaceSplits>? Splits = null,
    CueKeys? CueKeys = null,
    ImmutableList<MacroIconPick>? RecentMacroIcons = null,
    Shell Shell = Shell.Classic,
    ImmutableSortedDictionary<string, Shell>? ShellFor = null,
    WorldShellLayout? World = null,
    bool ShellPromptSeen = false)
{
    public CueKeys KeysForCues => (CueKeys ?? Studio.CueKeys.Default).Sound();

    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static readonly StudioLayout Default = new([], Snapping.Default);

    private static readonly IReadOnlyDictionary<string, string> PanelsSinceRenamed = new Dictionary<string, string> { ["Looks"] = "Environment" };

    public WorkspaceArrangement Arrangement => Workspaces.Of(Workspace);

    public WorkspaceSplits SplitsOf(Workspace workspace) =>
        Splits?.GetValueOrDefault(workspace.ToString(), Workspaces.Of(workspace).Splits) ?? Workspaces.Of(workspace).Splits;

    public StudioLayout WithSplits(Workspace workspace, WorkspaceSplits splits) => this with
    {
        Splits = (Splits ?? ImmutableSortedDictionary.Create<string, WorkspaceSplits>(StringComparer.Ordinal)).SetItem(workspace.ToString(), splits),
    };

    public Shell? OwnShellOf(Workspace workspace) =>
        ShellFor is not null && ShellFor.TryGetValue(workspace.ToString(), out var own) ? own : null;

    public Shell ShellIn(Workspace workspace) => OwnShellOf(workspace) ?? Shell;

    [JsonIgnore]
    public Shell ShellInView => ShellIn(Workspace);

    // A workspace with no layout of its own follows the general one, and takes no room in the file.
    public StudioLayout WithShellFor(Workspace workspace, Shell? own)
    {
        var kept = ShellFor ?? ImmutableSortedDictionary.Create<string, Shell>(StringComparer.Ordinal);
        var changed = own is { } shell ? kept.SetItem(workspace.ToString(), shell) : kept.Remove(workspace.ToString());
        return this with { ShellFor = changed.IsEmpty ? null : changed };
    }

    // Changes whichever setting decides the workspace in view: its own if it has one, the general one if not.
    public StudioLayout Wearing(Shell shell) =>
        OwnShellOf(Workspace) is null ? this with { Shell = shell } : WithShellFor(Workspace, shell);

    public StudioLayout Swapped() => Wearing(ShellInView == Shell.World ? Shell.Classic : Shell.World);

    [JsonIgnore]
    public WorldShellLayout InTheWorld => World ?? WorldShellLayout.Default;

    // A World-first left as it comes takes no room in the file.
    public StudioLayout WithWorld(WorldShellLayout world) => this with { World = world == WorldShellLayout.Default ? null : world };

    public bool IsFloating(string panel) => Floating.Contains(panel);

    public StudioLayout Floated(string panel, bool floating) =>
        this with { Floating = floating ? Floating.Add(panel) : Floating.Remove(panel) };

    // A panel that is no more cannot be put back from its window, so it is not kept floating.
    public StudioLayout FloatingOnly(IReadOnlyCollection<string> panels) =>
        Floating.All(panels.Contains) ? this : this with { Floating = Floating.Intersect(panels) };

    public StageOutline OutlineOf(string stage) => Outlines?.GetValueOrDefault(stage) ?? StageOutline.Nothing;

    // A stage with nothing kept about it takes no room in the file.
    public StudioLayout WithOutline(string stage, StageOutline outline)
    {
        if (ReferenceEquals(outline, OutlineOf(stage)))
        {
            return this;
        }

        var outlines = Outlines ?? ImmutableSortedDictionary.Create<string, StageOutline>(StringComparer.Ordinal);
        return this with { Outlines = outline.IsNothing ? outlines.Remove(stage) : outlines.SetItem(stage, outline) };
    }

    public string ToJson() => JsonSerializer.Serialize(this, Format);

    public static StudioLayout FromJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<StudioLayout>(json, Format)?.Sound() ?? Default;
        }
        catch (JsonException)
        {
            return Default;
        }
    }

    // A layout saved before there were workspaces has neither a workspace nor their splits, and opens in Build with the usual ones.
    // One saved before there were two layouts names neither, and opens in the classic window.
    private StudioLayout Sound() => this with
    {
        Floating = (Floating ?? []).Where(panel => panel is not null).Select(panel => PanelsSinceRenamed.GetValueOrDefault(panel, panel)).ToImmutableSortedSet(),
        Snapping = Snapping.Sound(),
        Outlines = Outlines?.Where(pair => pair.Value is not null).ToImmutableSortedDictionary(pair => pair.Key, pair => pair.Value.Sound(), StringComparer.Ordinal),
        Workspace = Enum.IsDefined(Workspace) ? Workspace : Workspace.Build,
        Splits = Splits?
            .Where(pair => Enum.TryParse<Workspace>(pair.Key, out _))
            .ToImmutableSortedDictionary(pair => pair.Key, pair => pair.Value.Sound(Workspaces.Of(Enum.Parse<Workspace>(pair.Key)).Splits), StringComparer.Ordinal),
        RecentMacroIcons = RecentMacroIcons is null ? null : IconShelves.SoundRecents(RecentMacroIcons),
        Shell = Enum.IsDefined(Shell) ? Shell : Shell.Classic,
        ShellFor = SoundShells(ShellFor),
        World = World?.Sound(),
    };

    private static ImmutableSortedDictionary<string, Shell>? SoundShells(ImmutableSortedDictionary<string, Shell>? shells)
    {
        var sound = shells?
            .Where(pair => Enum.TryParse<Workspace>(pair.Key, out _) && Enum.IsDefined(pair.Value))
            .ToImmutableSortedDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        return sound is { IsEmpty: false } ? sound : null;
    }

    [JsonIgnore]
    public ImmutableList<MacroIconPick> MacroIconsUsedLately => IconShelves.SoundRecents(RecentMacroIcons);

    public StudioLayout WithMacroIconUsed(MacroIconPick pick) => this with { RecentMacroIcons = IconShelves.Remembering(RecentMacroIcons, pick) };
}
