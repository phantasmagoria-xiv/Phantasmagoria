using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Storage;

internal sealed class LookStore(string path, IPluginLog log)
{
    public LookLibrary Library { get; } = Read(path, log);

    public void Persist()
    {
        try
        {
            File.WriteAllText(path, Library.ToJson());
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save the look library");
        }
    }

    // A library that cannot be read is started afresh, and the studio opens all the same.
    private static LookLibrary Read(string path, IPluginLog log)
    {
        try
        {
            return File.Exists(path) ? LookLibrary.FromJson(File.ReadAllText(path)) : new LookLibrary();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            log.Warning(failure, "Could not read the look library");
            return new LookLibrary();
        }
    }
}
