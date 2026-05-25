using System.Text.Json;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Macros;

namespace Phantasmagoria.Storage;

// The macros whose icons Phantasmagoria looks after, for every character played on this computer.
internal sealed class RememberedIconStore(string path, IPluginLog log)
{
    public RememberedIcons Book { get; private set; } = Read(path, log);

    public void Keep(RememberedIcons book)
    {
        if (ReferenceEquals(book, Book) || (book.SetAgainAtLogin == Book.SetAgainAtLogin && book.Sound.SequenceEqual(Book.Sound)))
        {
            return;
        }

        Book = book;
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(Book));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save which macro icons to set again");
        }
    }

    private static RememberedIcons Read(string path, IPluginLog log)
    {
        try
        {
            var read = File.Exists(path) ? JsonSerializer.Deserialize<RememberedIcons>(File.ReadAllText(path)) : null;
            return read is null ? new RememberedIcons() : read with { Macros = read.Sound };
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning(failure, "Could not read which macro icons to set again");
            return new RememberedIcons();
        }
    }
}
