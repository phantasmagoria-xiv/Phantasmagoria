using System.Collections.Concurrent;
using System.Numerics;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Phantasmagoria.Core.Assets;

namespace Phantasmagoria.Interop.Assets;

// A poster is a copy of a plain square from the game's own zones whose material cuts away what is transparent, its
// material and texture swapped for ours. Each picture gets its own model path, so posters of different pictures never
// share a texture. The files stay in our folder. Penumbra serves them while a scene shows them.
internal sealed class PosterAssets(IDataManager data, PictureTextures pictureFiles, PenumbraLink penumbra, IPluginLog log)
{
    private const string TemplateModel = "bg/ex5/01_xkt_x6/rad/x6r3/bgparts/x6r3_a1_log01.mdl";
    private const string TemplateMaterial = "bg/ex5/01_xkt_x6/rad/x6r3/material/x6r3_a1_log01a.mtrl";
    private const string TemplateTexture = "bg/ex5/01_xkt_x6/rad/x6r3/texture/x6r3_a1_log01_d.tex";
    private const char PosterUse = 'p';

    private readonly ConcurrentDictionary<string, Poster?> made = new();
    private Template? template;

    private sealed record Poster(string ModelPath, IReadOnlyDictionary<string, string> Files);

    // The plain square's own size and where its centre lies, so a poster can be sized and stood by its foot.
    public sealed record Template(Vector3 Size, Vector3 Centre);

    public string? WhyNot => !penumbra.IsAvailable ? "Posters need Penumbra. It's what hands the plugin's own files to the game." : null;

    public Template? Shape => template ??= ReadTemplate();

    // The model to make for a picture, once its files are written and Penumbra serves them. Until then, nothing.
    // A sign's letters may light themselves: their material then shines in that colour.
    public string? ModelOf(string digest, Vector3 shine = default)
    {
        if (made.TryGetValue(digest, out var poster))
        {
            return poster is not null && penumbra.IsServing(poster.ModelPath) ? poster.ModelPath : null;
        }

        if (WhyNot is not null || pictureFiles.FileOf(digest) is not { } texture)
        {
            return null;
        }

        made[digest] = null;
        _ = Task.Run(async () =>
        {
            try
            {
                made[digest] = await MakeAsync(digest, await texture, shine);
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

        penumbra.Serve(nameof(PosterAssets), files);
    }

    public void Forget(string digest)
    {
        made.TryRemove(digest, out _);
        foreach (var ending in new[] { ".mdl", ".mtrl" })
        {
            var file = Path.Combine(pictureFiles.Folder, PosterUse + digest + ending);
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }

    private async Task<Poster> MakeAsync(string digest, string texture, Vector3 shine)
    {
        var modelPath = $"{PictureTextures.Prefix}poster/{digest}.mdl";
        var materialPath = PathSwap.Fitted(PictureTextures.Prefix, PosterUse + digest, ".mtrl", TemplateMaterial.Length);
        var texturePath = pictureFiles.GamePathFor(digest, PosterUse, TemplateTexture.Length);
        var files = new Dictionary<string, string>
        {
            [modelPath] = Path.Combine(pictureFiles.Folder, PosterUse + digest + ".mdl"),
            [materialPath] = Path.Combine(pictureFiles.Folder, PosterUse + digest + ".mtrl"),
            [texturePath] = texture,
        };

        if (!File.Exists(files[modelPath]) || !File.Exists(files[materialPath]))
        {
            var model = data.GetFile(TemplateModel)?.Data ?? throw new InvalidOperationException("The poster's model is missing from the game.");
            var material = data.GetFile(TemplateMaterial)?.Data ?? throw new InvalidOperationException("The poster's material is missing from the game.");
            var swapped = PathSwap.Swapped(material, TemplateTexture, texturePath);
            if (shine != Vector3.Zero)
            {
                swapped = GameMaterial.WithConstant(swapped, GameMaterial.EmissiveColour, [shine.X, shine.Y, shine.Z]);
            }

            await File.WriteAllBytesAsync(files[materialPath], swapped);
            await File.WriteAllBytesAsync(files[modelPath], PathSwap.Swapped(model, TemplateMaterial, materialPath));
        }

        return new Poster(modelPath, files);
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
