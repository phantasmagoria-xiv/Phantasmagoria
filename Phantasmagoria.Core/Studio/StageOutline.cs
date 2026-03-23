using System.Collections.Immutable;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

// What one host keeps about a stage's outline on their own machine, none of which is ever sent:
// folders made but still empty, which folders are folded, each folder's colour, and the items hidden or locked while working.
public sealed record StageOutline(
    ImmutableSortedSet<string> EmptyFolders,
    ImmutableSortedSet<string> Folded,
    ImmutableSortedDictionary<string, int> FolderColours,
    ImmutableSortedSet<Guid> Hidden,
    ImmutableSortedSet<Guid> Locked)
{
    public static readonly StageOutline Nothing = new(
        ImmutableSortedSet.Create<string>(StringComparer.Ordinal),
        ImmutableSortedSet.Create<string>(StringComparer.Ordinal),
        ImmutableSortedDictionary.Create<string, int>(StringComparer.Ordinal),
        [],
        []);

    public bool IsNothing => EmptyFolders.IsEmpty && Folded.IsEmpty && FolderColours.IsEmpty && Hidden.IsEmpty && Locked.IsEmpty;

    // Every folder of the stage: those the scene's groups make, and those here that hold nothing yet.
    public IReadOnlySet<string> FoldersWith(Scene scene)
    {
        var folders = scene.Folders().ToHashSet(StringComparer.Ordinal);
        folders.UnionWith(EmptyFolders.SelectMany(GroupPath.Lineage));
        return folders;
    }

    public int ColourOf(string folder) => FolderColours.GetValueOrDefault(folder);

    public StageOutline WithFolder(string folder) => GroupPath.Clean(folder) == folder ? Changed(this with { EmptyFolders = EmptyFolders.Add(folder) }) : this;

    public StageOutline WithoutFolder(string folder) => Changed(this with
    {
        EmptyFolders = EmptyFolders.Except(EmptyFolders.Where(path => GroupPath.IsWithin(path, folder))),
        Folded = Folded.Except(Folded.Where(path => GroupPath.IsWithin(path, folder))),
        FolderColours = FolderColours.RemoveRange(FolderColours.Keys.Where(path => GroupPath.IsWithin(path, folder))),
    });

    public StageOutline WithFolderMoved(string from, string to)
    {
        string Moved(string path) => GroupPath.Moved(path, from, to);
        var colours = FolderColours.Where(pair => !GroupPath.IsWithin(pair.Key, to)).Select(pair => KeyValuePair.Create(Moved(pair.Key), pair.Value));
        return Changed(new StageOutline(
            Paths(EmptyFolders.Select(Moved)),
            Paths(Folded.Select(Moved)),
            Nothing.FolderColours.SetItems(colours),
            Hidden,
            Locked));
    }

    public StageOutline Folding(IEnumerable<string> folders, bool folded) =>
        Changed(this with { Folded = folded ? Folded.Union(folders) : Folded.Except(folders) });

    public StageOutline Coloured(string folder, int tag) => Changed(this with
    {
        FolderColours = ColourTag.Clean(tag) == ColourTag.None ? FolderColours.Remove(folder) : FolderColours.SetItem(folder, tag),
    });

    public StageOutline Hiding(IEnumerable<Guid> ids, bool hidden) =>
        Changed(this with { Hidden = hidden ? Hidden.Union(ids) : Hidden.Except(ids) });

    public StageOutline Locking(IEnumerable<Guid> ids, bool locked) =>
        Changed(this with { Locked = locked ? Locked.Union(ids) : Locked.Except(ids) });

    // After an edit made here: a folder the edit emptied is kept as an empty one, and an empty one the edit filled is the scene's from now on.
    public StageOutline Following(Scene before, Scene after)
    {
        var filled = after.Folders();
        var emptied = before.Folders().Where(folder => !filled.Contains(folder));
        return Changed(this with { EmptyFolders = EmptyFolders.Union(emptied).Except(filled) });
    }

    // After a folder was moved or renamed here: what was kept about it goes with it, and the folder it left stays even if that was all it held.
    public StageOutline AfterFolderMoved(string from, string to, Scene before, Scene after) =>
        WithFolderMoved(from, to).Following(before, after).WithoutFolder(from);

    // Items no longer on the stage are let go of. Only worth doing with the stage's own scene in hand.
    public StageOutline Without(Func<Guid, bool> isGone) =>
        Changed(this with { Hidden = Hidden.Except(Hidden.Where(isGone)), Locked = Locked.Except(Locked.Where(isGone)) });

    // As read from a file: anything missing is empty, and nothing is kept that could not be a folder or a colour.
    public StageOutline Sound() => new(
        Paths(EmptyFolders ?? []),
        Paths(Folded ?? []),
        Nothing.FolderColours.SetItems((FolderColours ?? Nothing.FolderColours).Where(pair => IsAFolder(pair.Key) && ColourTag.Clean(pair.Value) != ColourTag.None)),
        Hidden ?? [],
        Locked ?? []);

    private static ImmutableSortedSet<string> Paths(IEnumerable<string> paths) => paths.Where(IsAFolder).ToImmutableSortedSet(StringComparer.Ordinal);

    private static bool IsAFolder(string? path) => path is not null && GroupPath.Clean(path) == path;

    // Sets compare by what they are, not what they hold, so a change that changed nothing gives this same outline back.
    private StageOutline Changed(StageOutline wanted) =>
        wanted.EmptyFolders.SetEquals(EmptyFolders)
        && wanted.Folded.SetEquals(Folded)
        && wanted.Hidden.SetEquals(Hidden)
        && wanted.Locked.SetEquals(Locked)
        && wanted.FolderColours.Count == FolderColours.Count
        && wanted.FolderColours.All(pair => FolderColours.GetValueOrDefault(pair.Key) == pair.Value)
            ? this
            : wanted;
}
