using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Storage;

internal sealed class PrefabStore(string path, IPluginLog log)
{
    public PrefabLibrary Library { get; } = File.Exists(path) ? PrefabLibrary.FromJson(File.ReadAllText(path)) : new PrefabLibrary();

    public void Persist()
    {
        try
        {
            File.WriteAllText(path, Library.ToJson());
        }
        catch (IOException failure)
        {
            log.Warning(failure, "Could not save the prefab library");
        }
    }
}
