using System.Numerics;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Scenes;
using KernelTexture = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture;

namespace Phantasmagoria.Interop.Lighting;

// A group picture ready for lights: one frame for a still picture, each frame cut from the sheet for a moving one.
// The game texture of each frame is made once and shared by every light showing it, each light holding its own reference.
internal sealed class ProjectedPicture : IDisposable
{
    private readonly ITextureProvider textures;
    private readonly IReadOnlyList<IDalamudTextureWrap> frames;
    private readonly nint[] kernels;

    private ProjectedPicture(ITextureProvider textures, PictureSheet? sheet, IReadOnlyList<IDalamudTextureWrap> frames)
    {
        this.textures = textures;
        Sheet = sheet;
        this.frames = frames;
        kernels = new nint[frames.Count];
    }

    public PictureSheet? Sheet { get; }

    public static async Task<ProjectedPicture> LoadAsync(ITextureProvider textures, string path)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        var sheet = PictureSheet.Read(bytes);
        var whole = await textures.CreateFromImageAsync(bytes);
        if (sheet is null)
        {
            return new ProjectedPicture(textures, null, [whole]);
        }

        var cut = new List<IDalamudTextureWrap>(sheet.Frames);
        try
        {
            for (var frame = 0; frame < sheet.Frames; frame++)
            {
                var (u0, v0, u1, v1) = sheet.Corners(frame);
                var crop = new TextureModificationArgs { Uv0 = new Vector2(u0, v0), Uv1 = new Vector2(u1, v1) };
                cut.Add(await textures.CreateFromExistingTextureAsync(whole, crop, leaveWrapOpen: true));
            }
        }
        catch
        {
            cut.ForEach(frame => frame.Dispose());
            throw;
        }
        finally
        {
            whole.Dispose();
        }

        return new ProjectedPicture(textures, sheet, cut);
    }

    // A reference the caller owns, for a light to hold and release.
    public unsafe KernelTexture* Take(int frame)
    {
        frame = Math.Clamp(frame, 0, frames.Count - 1);
        if (kernels[frame] == 0)
        {
            kernels[frame] = textures.ConvertToKernelTexture(frames[frame], true);
        }

        var kernel = (KernelTexture*)kernels[frame];
        kernel->IncRef();
        return kernel;
    }

    public unsafe void Dispose()
    {
        foreach (var kernel in kernels.Where(kernel => kernel != 0))
        {
            ((KernelTexture*)kernel)->DecRef();
        }

        Array.Clear(kernels);
        foreach (var frame in frames)
        {
            frame.Dispose();
        }
    }
}
