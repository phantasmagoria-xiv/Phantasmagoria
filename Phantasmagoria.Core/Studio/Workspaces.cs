namespace Phantasmagoria.Core.Studio;

public enum Workspace
{
    Build,
    Light,
    Perform,
}

public enum PanelSlot
{
    Left,
    Centre,
    Below,
    Right,
}

// Where the dividers of one workspace stand: the left and right columns as shares of the width, and the lower
// centre pane as a share of the height.
public readonly record struct WorkspaceSplits(float Left, float Right, float Below)
{
    private const float SmallestShare = 0.1f;
    private const float LargestShare = 0.8f;

    public WorkspaceSplits Sound(WorkspaceSplits otherwise) => new(
        ShareOr(Left, otherwise.Left),
        ShareOr(Right, otherwise.Right),
        ShareOr(Below, otherwise.Below));

    private static float ShareOr(float share, float otherwise) =>
        float.IsNaN(share) || share <= 0f ? otherwise : Math.Clamp(share, SmallestShare, LargestShare);
}

// A named arrangement of the studio: which panels are shown, and in which part of the window. Panels go by their titles.
public sealed record WorkspaceArrangement(
    Workspace Workspace,
    string Name,
    string Purpose,
    IReadOnlyList<string> Left,
    IReadOnlyList<string> Centre,
    IReadOnlyList<string> Below,
    IReadOnlyList<string> Right,
    WorkspaceSplits Splits)
{
    public IEnumerable<string> Panels => Left.Concat(Centre).Concat(Below).Concat(Right);

    public IReadOnlyList<string> In(PanelSlot slot) => slot switch
    {
        PanelSlot.Left => Left,
        PanelSlot.Centre => Centre,
        PanelSlot.Below => Below,
        _ => Right,
    };

    public PanelSlot? SlotOf(string panel)
    {
        foreach (var slot in Enum.GetValues<PanelSlot>())
        {
            if (In(slot).Contains(panel))
            {
                return slot;
            }
        }

        return null;
    }
}

public static class Workspaces
{
    public const string Outliner = "Outliner";
    public const string Inspector = "Inspector";
    public const string Furnishings = "Furnishings";
    public const string Lights = "Lights";
    public const string Effects = "Effects";
    public const string Prefabs = "Prefabs";
    public const string Looks = "Looks";
    public const string ShareCodes = "Share codes";
    public const string CuePad = "Cue pad";
    public const string Timeline = "Timeline";
    public const string Beat = "Beat";

    public static readonly IReadOnlyList<WorkspaceArrangement> All =
    [
        new(
            Workspace.Build,
            "Build",
            "Dress the stage: the catalogues to place from, the outliner and the inspector.",
            [Outliner],
            [Furnishings, Lights, Effects, Prefabs, Looks, ShareCodes],
            [],
            [Inspector],
            new WorkspaceSplits(0.26f, 0.3f, 0.4f)),
        new(
            Workspace.Light,
            "Light",
            "Light the stage: the beat and what keeps time with it, the cues, and the inspector.",
            [Outliner],
            [Beat, Lights, Looks],
            [CuePad, Timeline],
            [Inspector],
            new WorkspaceSplits(0.24f, 0.28f, 0.45f)),
        new(
            Workspace.Perform,
            "Perform",
            "Run the show: the cue pads and the timeline, with everything else out of the way.",
            [],
            [CuePad],
            [Timeline],
            [],
            new WorkspaceSplits(0.24f, 0.28f, 0.42f)),
    ];

    public static WorkspaceArrangement Of(Workspace workspace) =>
        All.FirstOrDefault(arrangement => arrangement.Workspace == workspace) ?? All[0];

    // The workspace to show a panel in when it is asked for from one that leaves it out.
    public static Workspace? NearestShowing(string panel, Workspace from) =>
        Of(from).SlotOf(panel) is not null ? from : All.FirstOrDefault(arrangement => arrangement.SlotOf(panel) is not null)?.Workspace;
}
