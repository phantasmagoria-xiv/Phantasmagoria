using System.Text.Json;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Consent;

namespace Phantasmagoria.Storage;

internal sealed class ConsentStore(string path, IPluginLog log)
{
    public ConsentBook Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<ConsentBook>(File.ReadAllText(path)) ?? ConsentBook.Empty : ConsentBook.Empty;
        }
        catch (Exception failure) when (failure is IOException or JsonException)
        {
            log.Warning(failure, "Could not read the consent choices; every troupe will ask again");
            return ConsentBook.Empty;
        }
    }

    public void Save(ConsentBook book)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(book));
        }
        catch (IOException failure)
        {
            log.Warning(failure, "Could not save the consent choices");
        }
    }
}
