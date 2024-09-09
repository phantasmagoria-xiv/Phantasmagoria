using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Storage;

internal sealed class LookStore(string path, IPluginLog log)
{
    public LookLibrary Library { get; } = File.Exists(path) ? LookLibrary.FromJson(File.ReadAllText(path)) : new LookLibrary();

    public void Persist()
    {
        try
        {
            File.WriteAllText(path, Library.ToJson());
        }
        catch (IOException failure)
        {
            log.Warning(failure, "Could not save the look library");
        }
    }
}
