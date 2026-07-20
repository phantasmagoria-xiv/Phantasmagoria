using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Assets;
using Phantasmagoria.Net;

namespace Phantasmagoria.Interop.Assets;

// A group's model as game files: each frame of its shape written over the game's simplest model, and a copy of the
// poster's material painted with the chosen picture, or plain white, and tinted. The files stay in our folder;
// Penumbra serves them while a scene shows them.
internal sealed class ModelAssets(IDataManager data, PictureTextures pictureFiles, ModelCache shapes, PenumbraLink penumbra, IPluginLog log)
{
    private const string TemplateModel = "bg/ex5/01_xkt_x6/rad/x6r3/bgparts/x6r3_a1_log01.mdl";
    private const string TemplateMaterial = "bg/ex5/01_xkt_x6/rad/x6r3/material/x6r3_a1_log01a.mtrl";
    private const string TemplateTexture = "bg/ex5/01_xkt_x6/rad/x6r3/texture/x6r3_a1_log01_d.tex";
    private const char ModelUse = 'm';

    private readonly ConcurrentDictionary<Look, Made?> made = new();

    // What a placed model looks like. Models that look alike share their files.
    public sealed record Look(string Shape, string? Picture, uint? Tint);

    public sealed record Made(string[] Frames, ModelShape Shape, IReadOnlyDictionary<string, string> Files);

    public string? WhyNot => !penumbra.IsAvailable ? "The group's models need Penumbra. It's what hands the plugin's own files to the game." : null;

    // The frames to make, once written and served. Until then, nothing.
    public Made? MadeOf(Look look)
    {
        if (made.TryGetValue(look, out var ready))
        {
            return ready is not null && ready.Frames.All(penumbra.IsServing) ? ready : null;
        }

        if (WhyNot is not null || shapes.ShapeOf(look.Shape) is not { } shape)
        {
            return null;
        }

        var texture = look.Picture is null ? Task.FromResult<string?>(null) : pictureFiles.FileOf(look.Picture)?.ContinueWith(task => (string?)task.Result);
        if (texture is null)
        {
            return null;
        }

        made[look] = null;
        _ = Task.Run(async () =>
        {
            try
            {
                made[look] = await MakeAsync(look, shape, await texture);
            }
            catch (Exception failure)
            {
                log.Warning(failure, "The model {Shape} could not be made", look.Shape);
                made.TryRemove(look, out _);
            }
        });
        return null;
    }

    public void Serve(IEnumerable<Look> looks)
    {
        var files = new Dictionary<string, string>();
        foreach (var look in looks)
        {
            if (made.TryGetValue(look, out var ready) && ready is not null)
            {
                foreach (var (gamePath, file) in ready.Files)
                {
                    files[gamePath] = file;
                }
            }
        }

        penumbra.Serve(nameof(ModelAssets), files);
    }

    // A shape or picture taken down: every look made from it is forgotten and its files deleted.
    public void Forget(string digest)
    {
        foreach (var (look, ready) in made.Where(pair => pair.Key.Shape == digest || pair.Key.Picture == digest).ToArray())
        {
            made.TryRemove(look, out _);
            foreach (var file in ready?.Files.Values.Where(file => !file.EndsWith(".tex", StringComparison.Ordinal)) ?? [])
            {
                File.Delete(file);
            }
        }
    }

    private async Task<Made> MakeAsync(Look look, ModelShape shape, string? picture)
    {
        var model = data.GetFile(TemplateModel)?.Data ?? throw new InvalidOperationException("The model template is missing from the game.");
        var material = data.GetFile(TemplateMaterial)?.Data ?? throw new InvalidOperationException("The material template is missing from the game.");
        var stem = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{look.Shape}|{look.Picture}|{look.Tint}")))[..40];
        var materialPath = PathSwap.Fitted(PictureTextures.Prefix, ModelUse + stem, ".mtrl", TemplateMaterial.Length);
        var (texturePath, textureFile) = picture is null
            ? (PathSwap.Fitted(PictureTextures.Prefix, "white", ".tex", TemplateTexture.Length), await WhiteAsync())
            : (pictureFiles.GamePathFor(look.Picture!, ModelUse, TemplateTexture.Length), picture);
        var files = new Dictionary<string, string>
        {
            [materialPath] = Path.Combine(pictureFiles.Folder, ModelUse + stem + ".mtrl"),
            [texturePath] = textureFile,
        };

        var tint = look.Tint is { } rgb ? new Vector3((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF) / 255f : Vector3.One;
        await File.WriteAllBytesAsync(files[materialPath], GameMaterial.Tinted(PathSwap.Swapped(material, TemplateTexture, texturePath), tint));

        var frames = new string[shape.Frames.Length];
        for (var index = 0; index < frames.Length; index++)
        {
            var frame = shape.Frames[index];
            frames[index] = $"{PictureTextures.Prefix}model/{stem}/{index}.mdl";
            var file = Path.Combine(pictureFiles.Folder, $"{ModelUse}{stem}.{index}.mdl");
            files[frames[index]] = file;
            var written = GameModel.Written(model, frame.Positions, frame.Normals, shape.Uvs, shape.Indices);
            await File.WriteAllBytesAsync(file, PathSwap.Swapped(written, TemplateMaterial, materialPath));
        }

        return new Made(frames, shape, files);
    }

    private async Task<string> WhiteAsync()
    {
        var file = Path.Combine(pictureFiles.Folder, "white.tex");
        if (!File.Exists(file))
        {
            Directory.CreateDirectory(pictureFiles.Folder);
            await File.WriteAllBytesAsync(file, GameTexture.FromRgba(Enumerable.Repeat((byte)255, 4 * 4 * 4).ToArray(), 4, 4));
        }

        return file;
    }
}
