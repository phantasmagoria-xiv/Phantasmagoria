using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Net;
using GameLight = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Light;
using KernelTexture = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture;

namespace Phantasmagoria.Interop.Lighting;

internal sealed record LightPattern(Gobo? Gobo, string? Picture);

// The pattern goes into the render light alone: the scene light's own texture handle, which the game may share, stays empty.
// The render light owns what it is given and releases it when the light is destroyed.
// A picture still on its way shows the light's game pattern, if it has one, until it arrives.
internal sealed unsafe class GoboProjector(ITextureProvider textures, IDataManager data, PictureCache pictures, IPluginLog log) : IDisposable
{
    private readonly Dictionary<int, IDalamudTextureWrap?> loaded = [];
    private readonly Dictionary<string, Task<IDalamudTextureWrap>> pictured = [];
    private readonly List<Task<IDalamudTextureWrap>> leaving = [];

    // Gives what the light now shows, which is what was asked for once any picture has arrived.
    public LightPattern? Project(GameLight* light, LightPattern? wanted, LightPattern? showing)
    {
        var render = light->RenderLight;
        if (render == null)
        {
            return showing;
        }

        var picture = wanted?.Picture is { } digest ? PictureOf(digest) : null;
        var shown = wanted is null ? null : picture is null ? wanted with { Picture = null } : wanted;
        if (shown == showing)
        {
            return showing;
        }

        var wrap = picture ?? (shown?.Gobo is { } gobo ? WrapOf(gobo) : null);
        var texture = wrap is null ? null : (KernelTexture*)textures.ConvertToKernelTexture(wrap, true);
        var previous = render->ProjectedTexture;
        render->ProjectedTexture = texture;
        if (previous != null)
        {
            previous->DecRef();
        }

        return shown;
    }

    // Gives the pictures that were taken down: lights showing them are projected again, then Release lets their textures go.
    public IReadOnlyList<string> Forgotten()
    {
        var gone = pictures.DropTakenDown();
        foreach (var digest in gone)
        {
            if (pictured.Remove(digest, out var loading))
            {
                leaving.Add(loading);
            }
        }

        return gone;
    }

    public void Release()
    {
        foreach (var loading in leaving.Where(loading => loading.IsCompletedSuccessfully))
        {
            loading.Result.Dispose();
        }

        leaving.Clear();
    }

    public void Dispose()
    {
        foreach (var wrap in loaded.Values)
        {
            wrap?.Dispose();
        }

        foreach (var loading in pictured.Values.Where(loading => loading.IsCompletedSuccessfully))
        {
            loading.Result.Dispose();
        }

        loaded.Clear();
        pictured.Clear();
    }

    private IDalamudTextureWrap? PictureOf(string digest)
    {
        if (!pictured.TryGetValue(digest, out var loading))
        {
            if (pictures.PathOf(digest) is not { } path)
            {
                return null;
            }

            loading = PictureCache.ReadAsync(textures, path);
            loading.ContinueWith(failed => log.Warning(failed.Exception, "The picture {Digest} could not be read", digest), TaskContinuationOptions.OnlyOnFaulted);
            pictured[digest] = loading;
        }

        return loading.IsCompletedSuccessfully ? loading.Result : null;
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
