using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Net;
using GameLight = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Light;
using KernelTexture = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture;

namespace Phantasmagoria.Interop.Lighting;

internal sealed record LightPattern(Gobo? Gobo, string? Picture, int Frame = 0);

// The pattern goes into the render light alone: the scene light's own texture handle, which the game may share, stays empty.
// The render light owns what it is given and releases it when the light is destroyed.
// A picture still on its way shows the light's game pattern, if it has one, until it arrives.
internal sealed unsafe class GoboProjector(ITextureProvider textures, IDataManager data, PictureCache pictures, IPluginLog log) : IDisposable
{
    private readonly Dictionary<int, IDalamudTextureWrap?> loaded = [];
    private readonly Dictionary<string, Task<ProjectedPicture>> pictured = [];
    private readonly List<Task<ProjectedPicture>> leaving = [];

    // Gives what the light now shows, which is what was asked for once any picture has arrived.
    public LightPattern? Project(GameLight* light, LightPattern? wanted, LightPattern? showing)
    {
        var render = light->RenderLight;
        if (render == null)
        {
            return showing;
        }

        var picture = wanted?.Picture is { } digest ? PictureOf(digest) : null;
        var shown = wanted is null ? null : picture is null ? wanted with { Picture = null, Frame = 0 } : wanted;
        if (shown == showing)
        {
            return showing;
        }

        var texture = picture is not null
            ? picture.Take(shown!.Frame)
            : shown?.Gobo is { } gobo && WrapOf(gobo) is { } wrap ? (KernelTexture*)textures.ConvertToKernelTexture(wrap, true) : null;
        var previous = render->ProjectedTexture;
        render->ProjectedTexture = texture;
        if (previous != null)
        {
            previous->DecRef();
        }

        return shown;
    }

    // Others showing pictures hear of take-downs here, since the list of them is handed out once.
    public Action<IReadOnlyList<string>> Forgot { get; set; } = _ => { };

    // Null for a still picture, or one not yet read.
    public PictureSheet? SheetOf(string digest) => PictureOf(digest)?.Sheet;

    // The picture's frames as game textures, shared with posters and furnishings that play it. Null until read.
    public ProjectedPicture? FramesOf(string digest) => PictureOf(digest);

    // Gives the pictures that were taken down: lights showing them are projected again, then Release lets their textures go.
    public IReadOnlyList<string> Forgotten()
    {
        var gone = pictures.DropTakenDown();
        if (gone.Count > 0)
        {
            Forgot(gone);
        }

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

    private ProjectedPicture? PictureOf(string digest)
    {
        if (!pictured.TryGetValue(digest, out var loading))
        {
            if (pictures.PathOf(digest) is not { } path)
            {
                return null;
            }

            loading = ProjectedPicture.LoadAsync(textures, path);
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
