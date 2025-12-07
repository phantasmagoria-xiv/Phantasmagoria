using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Storage;

internal sealed class TableauStore(string folder, IPluginLog log)
{
    public Scene Load(string stageKey)
    {
        var path = PathFor(stageKey);
        if (!File.Exists(path))
        {
            return Scene.Empty;
        }

        var scene = TableauCodec.FromJson(File.ReadAllText(path));
        if (scene is null)
        {
            log.Warning("The tableau for {Stage} could not be read and was ignored", stageKey);
        }

        return scene ?? Scene.Empty;
    }

    public void Save(string stageKey, Scene scene)
    {
        try
        {
            if (scene.IsEmpty)
            {
                File.Delete(PathFor(stageKey));
                return;
            }

            Directory.CreateDirectory(folder);
            File.WriteAllText(PathFor(stageKey), TableauCodec.ToJson(scene));
        }
        catch (IOException failure)
        {
            log.Warning(failure, "Could not save the tableau for {Stage}", stageKey);
        }
    }

    private string PathFor(string stageKey) => Path.Combine(folder, $"{stageKey}.json");
}
