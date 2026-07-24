using System.Collections.Concurrent;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Assets;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Net;

namespace Phantasmagoria.Ui.Widgets;

// The stills shown on the studio's model tiles, drawn once each model has arrived. One is drawn plain while its picture
// is still on its way, and again painted when it comes.
internal sealed class ModelPortraits(ModelCache models, PictureCache pictures, ITextureProvider textures, ITextureReadbackProvider readback, IPluginLog log) : IDisposable
{
    private const int Side = 128;
    private const int Rgba8 = 28;

    private readonly ConcurrentDictionary<(string Shape, string? Picture), Task<IDalamudTextureWrap?>> drawn = new();

    public IDalamudTextureWrap? Of(GroupModel model)
    {
        if (models.ShapeOf(model.Digest) is not { } shape)
        {
            return null;
        }

        var painted = model.Picture is { } picture && pictures.PathOf(picture) is { } path ? path : null;
        var portrait = drawn.GetOrAdd((model.Digest, painted), _ => DrawnAsync(shape, painted));
        return portrait.IsCompletedSuccessfully ? portrait.Result : null;
    }

    public void Dispose()
    {
        foreach (var portrait in drawn.Values.Where(each => each.IsCompletedSuccessfully))
        {
            portrait.Result?.Dispose();
        }
    }

    private async Task<IDalamudTextureWrap?> DrawnAsync(ModelShape shape, string? picture)
    {
        try
        {
            var paint = picture is null ? null : await PaintOf(picture);
            var rgba = await Task.Run(() => ModelPortrait.Drawn(shape, Side, paint));
            return textures.CreateFromRaw(RawImageSpecification.Rgba32(Side, Side), rgba, "Phantasmagoria model portrait");
        }
        catch (Exception exception)
        {
            log.Warning(exception, "A model's portrait could not be drawn");
            return null;
        }
    }

    private async Task<ModelPortrait.Paint> PaintOf(string picture)
    {
        var bytes = await File.ReadAllBytesAsync(picture);
        using var whole = await textures.CreateFromImageAsync(bytes);
        var crop = new TextureModificationArgs { DxgiFormat = Rgba8 };
        if (PictureSheet.Read(bytes) is { } sheet)
        {
            var (u0, v0, u1, v1) = sheet.Corners(0);
            crop = crop with { Uv0 = new(u0, v0), Uv1 = new(u1, v1) };
        }

        var (specification, raw) = await readback.GetRawImageAsync(whole, crop);
        var packed = new byte[specification.Width * specification.Height * 4];
        for (var row = 0; row < specification.Height; row++)
        {
            Buffer.BlockCopy(raw, row * specification.Pitch, packed, row * specification.Width * 4, specification.Width * 4);
        }

        return new ModelPortrait.Paint(packed, specification.Width, specification.Height);
    }
}
