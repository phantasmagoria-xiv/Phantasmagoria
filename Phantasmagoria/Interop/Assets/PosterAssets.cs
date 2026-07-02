using System.Collections.Concurrent;
using System.Numerics;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Phantasmagoria.Core.Assets;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Net;

namespace Phantasmagoria.Interop.Assets;

// A poster is a copy of a plain square from the game's own zones, its material and texture swapped for ours: the
// group picture written as a game texture. Each picture gets its own model path, so posters of different pictures
// never share a texture. The files stay in our folder; Penumbra serves them while a scene shows them.
internal sealed class PosterAssets(string folder, IDataManager data, ITextureProvider textures, ITextureReadbackProvider readback, PictureCache pictures, PenumbraLink penumbra, IPluginLog log)
{
    private const string TemplateModel = "bg/ex4/05_zon_z5/rad/z5r3/bgparts/z5r3_a0_emb01.mdl";
    private const string TemplateMaterial = "bg/ex4/05_zon_z5/rad/z5r3/material/z5r3_a0_emb01a.mtrl";
    private const string TemplateTexture = "bg/ex4/05_zon_z5/rad/z5r3/texture/z5r3_a0_emb01_d.tex";
    private const string Prefix = "bg/phantasmagoria/";
    private const int Rgba8 = 28;

    private readonly ConcurrentDictionary<string, Poster?> made = new();
    private Template? template;

    private sealed record Poster(string ModelPath, IReadOnlyDictionary<string, string> Files);

    // The plain square's own size and where its centre lies, so a poster can be sized and stood by its foot.
    public sealed record Template(Vector3 Size, Vector3 Centre);

    public string? WhyNot => !penumbra.IsAvailable ? "Posters need Penumbra, which serves the plugin's own files to the game." : null;

    public Template? Shape => template ??= ReadTemplate();

    // The model to make for a picture, once its files are written and Penumbra serves them. Until then, nothing.
    public string? ModelOf(string digest)
    {
        if (made.TryGetValue(digest, out var poster))
        {
            return poster is not null && penumbra.IsServing(poster.Files.Keys.First()) ? poster.ModelPath : null;
        }

        if (pictures.PathOf(digest) is not { } picture || WhyNot is not null)
        {
            return null;
        }

        made[digest] = null;
        _ = Task.Run(async () =>
        {
            try
            {
                made[digest] = await MakeAsync(digest, picture);
            }
            catch (Exception failure)
            {
                log.Warning(failure, "The poster for {Digest} could not be made", digest);
                made.TryRemove(digest, out _);
            }
        });
        return null;
    }

    // Called each frame with what the scene shows: Penumbra serves exactly the posters in use, and nothing once none are.
    public void Serve(IReadOnlySet<string> digests)
    {
        var files = new Dictionary<string, string>();
        foreach (var digest in digests)
        {
            if (made.TryGetValue(digest, out var poster) && poster is not null)
            {
                foreach (var (gamePath, file) in poster.Files)
                {
                    files[gamePath] = file;
                }
            }
        }

        penumbra.Redirect(files);
    }

    public void Forget(string digest)
    {
        made.TryRemove(digest, out _);
        foreach (var ending in new[] { ".mdl", ".mtrl", ".tex" })
        {
            var file = Path.Combine(folder, digest + ending);
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }

    private async Task<Poster> MakeAsync(string digest, string picture)
    {
        var modelPath = $"{Prefix}poster/{digest}.mdl";
        var materialPath = PathSwap.Fitted(Prefix, digest, ".mtrl", TemplateMaterial.Length);
        var texturePath = PathSwap.Fitted(Prefix, digest, ".tex", TemplateTexture.Length);
        Directory.CreateDirectory(folder);
        var files = new Dictionary<string, string>
        {
            [modelPath] = Path.Combine(folder, digest + ".mdl"),
            [materialPath] = Path.Combine(folder, digest + ".mtrl"),
            [texturePath] = Path.Combine(folder, digest + ".tex"),
        };

        if (!files.Values.All(File.Exists))
        {
            var model = data.GetFile(TemplateModel)?.Data ?? throw new InvalidOperationException("The poster's model is missing from the game.");
            var material = data.GetFile(TemplateMaterial)?.Data ?? throw new InvalidOperationException("The poster's material is missing from the game.");
            await File.WriteAllBytesAsync(files[texturePath], await TextureOf(picture));
            await File.WriteAllBytesAsync(files[materialPath], PathSwap.Swapped(material, TemplateTexture, texturePath));
            await File.WriteAllBytesAsync(files[modelPath], PathSwap.Swapped(model, TemplateMaterial, materialPath));
        }

        return new Poster(modelPath, files);
    }

    // A moving picture's poster shows its first frame.
    private async Task<byte[]> TextureOf(string picture)
    {
        var bytes = await File.ReadAllBytesAsync(picture);
        var sheet = PictureSheet.Read(bytes);
        using var whole = await textures.CreateFromImageAsync(bytes);
        var crop = new TextureModificationArgs { DxgiFormat = Rgba8 };
        if (sheet is not null)
        {
            var (u0, v0, u1, v1) = sheet.Corners(0);
            crop = crop with { Uv0 = new Vector2(u0, v0), Uv1 = new Vector2(u1, v1) };
        }

        var (specification, raw) = await readback.GetRawImageAsync(whole, crop);
        var (width, height, pitch) = (specification.Width, specification.Height, specification.Pitch);
        var packed = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            Buffer.BlockCopy(raw, row * pitch, packed, row * width * 4, width * 4);
        }

        return GameTexture.FromRgba(packed, width, height);
    }

    private Template? ReadTemplate()
    {
        var bounds = data.GetFile<MdlFile>(TemplateModel)?.BoundingBoxes;
        if (bounds is not { Min.Length: >= 3, Max.Length: >= 3 } box)
        {
            return null;
        }

        var min = new Vector3(box.Min[0], box.Min[1], box.Min[2]);
        var max = new Vector3(box.Max[0], box.Max[1], box.Max[2]);
        return new Template(max - min, (min + max) / 2f);
    }
}
