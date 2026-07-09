using System.Text.Json;
using Dalamud.Plugin.Services;

namespace Phantasmagoria.Storage;

// One entry of the library, by the panel it comes from and its name there.
internal sealed record LibraryMark(string Shelf, string Name);

internal sealed record LibraryMarks(IReadOnlyList<LibraryMark> Recent, IReadOnlyList<LibraryMark> Favourites)
{
    public static readonly LibraryMarks None = new([], []);
}

// What was placed lately and what was starred in the library, for every character played on this computer.
internal sealed class LibraryMarkStore(string path, IPluginLog log)
{
    private const int MostRecent = 12;

    public LibraryMarks Marks { get; private set; } = Read(path, log);

    public bool IsFavourite(LibraryMark mark) => Marks.Favourites.Contains(mark);

    public void Placed(LibraryMark mark)
    {
        if (Marks.Recent.Count > 0 && Marks.Recent[0] == mark)
        {
            return;
        }

        Keep(Marks with { Recent = [mark, .. Marks.Recent.Where(each => each != mark).Take(MostRecent - 1)] });
    }

    public void ToggleFavourite(LibraryMark mark) =>
        Keep(Marks with { Favourites = IsFavourite(mark) ? [.. Marks.Favourites.Where(each => each != mark)] : [.. Marks.Favourites, mark] });

    private void Keep(LibraryMarks marks)
    {
        Marks = marks;
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(Marks));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save the library's recent and favourite entries");
        }
    }

    private static LibraryMarks Read(string path, IPluginLog log)
    {
        try
        {
            var read = File.Exists(path) ? JsonSerializer.Deserialize<LibraryMarks>(File.ReadAllText(path)) : null;
            return read is null ? LibraryMarks.None : new LibraryMarks(read.Recent ?? [], read.Favourites ?? []);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning(failure, "Could not read the library's recent and favourite entries");
            return LibraryMarks.None;
        }
    }
}
