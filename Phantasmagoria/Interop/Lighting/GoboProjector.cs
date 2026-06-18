using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Phantasmagoria.Core.Lights;
using GameLight = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Light;
using KernelTexture = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture;

namespace Phantasmagoria.Interop.Lighting;

// The pattern goes into the render light alone: the scene light's own texture handle, which the game may share, stays empty.
// The render light owns what it is given and releases it when the light is destroyed.
internal sealed unsafe class GoboProjector(ITextureProvider textures, IDataManager data, IPluginLog log) : IDisposable
{
    private readonly Dictionary<int, IDalamudTextureWrap?> loaded = [];

    public void Project(GameLight* light, Gobo? gobo)
    {
        var render = light->RenderLight;
        if (render == null)
        {
            return;
        }

        var texture = gobo is null || WrapOf(gobo) is not { } wrap ? null : (KernelTexture*)textures.ConvertToKernelTexture(wrap, true);
        var previous = render->ProjectedTexture;
        render->ProjectedTexture = texture;
        if (previous != null)
        {
            previous->DecRef();
        }
    }

    public void Dispose()
    {
        foreach (var wrap in loaded.Values)
        {
            wrap?.Dispose();
        }

        loaded.Clear();
    }

    private IDalamudTextureWrap? WrapOf(Gobo gobo)
    {
        if (!loaded.TryGetValue(gobo.Id, out var wrap))
        {
            wrap = data.GetFile<TexFile>(gobo.TexturePath) is { } file ? textures.CreateFromTexFile(file) : null;
            if (wrap is null)
            {
                log.Warning("The light pattern {Name} could not be read from {Path}", gobo.Name, gobo.TexturePath);
            }

            loaded[gobo.Id] = wrap;
        }

        return wrap;
    }
}
