using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Phantasmagoria.Core.Assets;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Interop.Assets;

// A housing item wearing a group picture: copies of the model holding the chosen surface and of that surface's
// material, the model pointed at the material and the material at the picture's texture by names of the same length.
// The item is made from its own shared group and our copy of that one part stands in for it, so the item the house
// placed itself and every other copy look as they always did. Penumbra will not serve a shared group, only its parts.
internal sealed partial class CoveredItems(IDataManager data, PictureTextures pictureFiles, PenumbraLink penumbra, IPluginLog log)
{
    private const uint ColourMap = 0x1E6FEF9C;
    private const char ItemUse = 'i';

    private readonly ConcurrentDictionary<string, IReadOnlyList<Surface>> surfacesByGroup = new();
    private readonly ConcurrentDictionary<FurnishingModel, Covering?> made = new();

    // A material of one of the item's models, counted across them in order, and the colour texture a picture replaces.
    public sealed record Surface(int Index, string ModelPath, string MaterialPath, string ColourTexture);

    private sealed record Covering(CoveredModel Model, IReadOnlyDictionary<string, string> Files);

    // The part of the item to give our model, our model, and how many materials it has.
    public sealed record CoveredModel(string Original, string Ours, int Materials);

    public string? WhyNot => !penumbra.IsAvailable ? "Pictures on furnishings need Penumbra. It's what hands the plugin's own files to the game." : null;

    // Surfaces with no colour texture of their own are left out. The rest keep their place in the count.
    public IReadOnlyList<Surface> SurfacesOf(FurnishingModel model) =>
        model.IsHousingItem ? surfacesByGroup.GetOrAdd(model.SharedGroupPath, ReadSurfaces) : [];

    // Our model for the covered part, once its files are made and served. Until then, or if it cannot be made, nothing.
    public CoveredModel? ModelOf(FurnishingModel model)
    {
        if (!model.IsCovered)
        {
            return null;
        }

        if (made.TryGetValue(model, out var covering))
        {
            return covering is not null && penumbra.IsServing(covering.Model.Ours) ? covering.Model : null;
        }

        if (WhyNot is not null || pictureFiles.FileOf(model.Picture!) is not { } texture)
        {
            return null;
        }

        made[model] = null;
        _ = Task.Run(async () =>
        {
            try
            {
                made[model] = await MakeAsync(model, await texture);
            }
            catch (Exception failure)
            {
                log.Warning(failure, "The picture could not be put on {Item}", model.SharedGroupPath);
            }
        });
        return null;
    }

    public string? OriginalOf(string ours) => made.Values.FirstOrDefault(covering => covering?.Model.Ours == ours)?.Model.Original;

    // Called each frame with the covered items the scene shows. Penumbra serves exactly their files.
    public void Serve(IEnumerable<FurnishingModel> covered)
    {
        var files = new Dictionary<string, string>();
        foreach (var model in covered)
        {
            if (made.TryGetValue(model, out var covering) && covering is not null)
            {
                foreach (var (gamePath, file) in covering.Files)
                {
                    files[gamePath] = file;
                }
            }
        }

        penumbra.Serve(nameof(CoveredItems), files);
    }

    public void Forget(string digest)
    {
        foreach (var (model, covering) in made.Where(pair => pair.Key.Picture == digest).ToArray())
        {
            made.TryRemove(model, out _);
            foreach (var file in covering?.Files.Values.Where(file => !file.EndsWith(".tex", StringComparison.Ordinal)) ?? [])
            {
                File.Delete(file);
            }
        }
    }

    private async Task<Covering> MakeAsync(FurnishingModel model, string texture)
    {
        var surface = SurfacesOf(model).FirstOrDefault(each => each.Index == model.Surface)
            ?? throw new InvalidOperationException($"{model.SharedGroupPath} has no surface {model.Surface} that takes a picture.");
        var stem = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{model.Picture}|{model.SharedGroupPath}|{model.Surface}")))[..40];
        var modelPath = PathSwap.Fitted(PictureTextures.Prefix, 'd' + stem, ".mdl", surface.ModelPath.Length);
        var materialPath = PathSwap.Fitted(PictureTextures.Prefix, 'm' + stem, ".mtrl", surface.MaterialPath.Length);
        var texturePath = pictureFiles.GamePathFor(model.Picture!, ItemUse, surface.ColourTexture.Length);
        var files = new Dictionary<string, string>
        {
            [modelPath] = Path.Combine(pictureFiles.Folder, stem + ".mdl"),
            [materialPath] = Path.Combine(pictureFiles.Folder, stem + ".mtrl"),
            [texturePath] = texture,
        };

        if (!File.Exists(files[modelPath]) || !File.Exists(files[materialPath]))
        {
            byte[] Original(string path) => data.GetFile(path)?.Data ?? throw new InvalidOperationException($"{path} is missing from the game.");
            await File.WriteAllBytesAsync(files[materialPath], PathSwap.SwappedEvery(Original(surface.MaterialPath), surface.ColourTexture, texturePath));
            await File.WriteAllBytesAsync(files[modelPath], PathSwap.SwappedEvery(Original(surface.ModelPath), surface.MaterialPath, materialPath));
        }

        var materials = data.GetFile<MdlFile>(surface.ModelPath)?.MaterialNameOffsets.Length ?? 0;
        return new Covering(new CoveredModel(surface.ModelPath, modelPath, materials), files);
    }

    private IReadOnlyList<Surface> ReadSurfaces(string groupPath)
    {
        var surfaces = new List<Surface>();
        try
        {
            var group = data.GetFile(groupPath)?.Data ?? [];
            var models = ModelName().Matches(Encoding.ASCII.GetString(group)).Select(match => match.Value).Distinct();
            var index = 0;
            foreach (var modelPath in models)
            {
                if (data.GetFile<MdlFile>(modelPath) is not { } model)
                {
                    continue;
                }

                foreach (var offset in model.MaterialNameOffsets)
                {
                    var materialPath = Text(model.Strings, (int)offset);
                    if (ColourTextureOf(materialPath) is { } colour)
                    {
                        surfaces.Add(new Surface(index, modelPath, materialPath, colour));
                    }

                    index++;
                }
            }
        }
        catch (Exception failure)
        {
            log.Warning(failure, "The surfaces of {Item} could not be read", groupPath);
        }

        return surfaces.Where(surface => surface.Index < FurnishingModel.MostSurfaces).ToList();
    }

    private string? ColourTextureOf(string materialPath)
    {
        try
        {
            var material = data.GetFile<MtrlFile>(materialPath);
            var sampler = material?.Samplers.FirstOrDefault(each => each.SamplerId == ColourMap);
            return material is not null && sampler is { } colour && colour.TextureIndex < material.TextureOffsets.Length
                ? Text(material.Strings, material.TextureOffsets[colour.TextureIndex].Offset)
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Text(byte[] strings, int offset)
    {
        var end = Array.IndexOf(strings, (byte)0, offset);
        return Encoding.ASCII.GetString(strings, offset, (end < 0 ? strings.Length : end) - offset);
    }

    [GeneratedRegex(@"bg[a-z0-9_/.\-]+\.mdl(?=\0)")]
    private static partial Regex ModelName();
}
