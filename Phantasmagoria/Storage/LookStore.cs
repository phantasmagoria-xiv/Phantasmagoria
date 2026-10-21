using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Lights;

namespace Phantasmagoria.Storage;

internal sealed class LookStore(string path, IPluginLog log)
    : LibraryFile<LookLibrary>(path, log, "environment presets", LookLibrary.FromJson, library => library.ToJson());

internal sealed class LightPresetStore(string path, IPluginLog log)
    : LibraryFile<LightPresetLibrary>(path, log, "light presets", LightPresetLibrary.FromJson, library => library.ToJson());

internal abstract class LibraryFile<T>(string path, IPluginLog log, string what, Func<string, T> fromJson, Func<T, string> toJson)
    where T : new()
{
    public T Library { get; } = Read(path, log, what, fromJson);

    public void Persist()
    {
        try
        {
            File.WriteAllText(path, toJson(Library));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save the {What}", what);
        }
    }

    // A library that cannot be read is started afresh, and the studio opens all the same.
    private static T Read(string path, IPluginLog log, string what, Func<string, T> fromJson)
    {
        try
        {
            return File.Exists(path) ? fromJson(File.ReadAllText(path)) : new T();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            log.Warning(failure, "Could not read the {What}", what);
            return new T();
        }
    }
}
