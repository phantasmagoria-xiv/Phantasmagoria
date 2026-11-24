using System.Text;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Interop.Lighting;
using BgObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.BgObject;
using KernelTexture = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture;
using TextureHandle = FFXIVClientStructs.FFXIV.Client.System.Resource.Handle.TextureResourceHandle;

namespace Phantasmagoria.Interop.Assets;

// A moving picture plays on posters and covered furnishings by giving our texture's resource the frame the clock is
// on, cut from the same frames the lights use. The texture first loaded from the file is kept aside, and put back
// once the picture stops showing. The resource is held meanwhile so it cannot go while it carries one of our frames.
// A resource owns one reference to whatever texture it holds, so each frame given it carries its own.
internal sealed unsafe class MovingTextures(GoboProjector frames, PictureTextures pictureFiles) : IDisposable
{
    private sealed class Held(nint handle, nint original, string digest)
    {
        public nint Handle { get; } = handle;

        public nint Original { get; set; } = original;

        public string Digest { get; } = digest;

        public nint Shown { get; set; }

        public bool Seen { get; set; }
    }

    private readonly Dictionary<nint, Held> held = [];

    // A resource's files are read and its own resources made. Until then its lists may not be filled in.
    public const byte Loaded = 7;

    // Each frame, with the objects showing pictures and how many materials each has.
    public void Play(IEnumerable<(nint Object, int Materials)> objects, double seconds, bool mayFlash, FlashLimit limit)
    {
        foreach (var each in held.Values)
        {
            each.Seen = false;
        }

        foreach (var (address, materials) in objects)
        {
            Visit((BgObject*)address, materials, seconds, mayFlash, limit);
        }

        foreach (var gone in held.Values.Where(each => !each.Seen).ToArray())
        {
            Restore(gone);
        }
    }

    public void Dispose()
    {
        foreach (var each in held.Values.ToArray())
        {
            Restore(each);
        }
    }

    private void Visit(BgObject* bg, int materials, double seconds, bool mayFlash, FlashLimit limit)
    {
        var model = bg == null ? null : bg->ModelResourceHandle;
        if (model == null || model->LoadState != Loaded || model->MaterialResourceHandles == null)
        {
            return;
        }

        for (var slot = 0; slot < materials; slot++)
        {
            var material = model->MaterialResourceHandles[slot];
            if (material == null || material->LoadState != Loaded || material->Textures == null)
            {
                continue;
            }

            for (var index = 0; index < material->TextureCount; index++)
            {
                var texture = material->Textures[index].TextureResourceHandle;
                if (texture != null && texture->LoadState == Loaded && texture->Texture != null)
                {
                    Show(texture, seconds, mayFlash, limit);
                }
            }
        }
    }

    private void Show(TextureHandle* texture, double seconds, bool mayFlash, FlashLimit limit)
    {
        if (!held.TryGetValue((nint)texture, out var each))
        {
            if (DigestOf(texture) is not { } digest || frames.SheetOf(digest) is null)
            {
                return;
            }

            texture->ResourceHandle.IncRef();
            each = held[(nint)texture] = new Held((nint)texture, (nint)texture->Texture, digest);
            each.Shown = each.Original;
        }

        each.Seen = true;
        if ((nint)texture->Texture != each.Shown)
        {
            // The game loaded the texture afresh, releasing what it held: what it put there becomes the one to give back.
            if (each.Shown != each.Original)
            {
                ((KernelTexture*)each.Original)->DecRef();
            }

            each.Original = (nint)texture->Texture;
            each.Shown = each.Original;
        }

        if (frames.FramesOf(each.Digest) is not { Sheet: { } sheet } picture)
        {
            return;
        }

        var frame = picture.Take(sheet.FrameAt(seconds, mayFlash, limit));
        if ((nint)frame == each.Shown)
        {
            frame->DecRef();
            return;
        }

        if (each.Shown != each.Original)
        {
            ((KernelTexture*)each.Shown)->DecRef();
        }

        texture->Texture = frame;
        each.Shown = (nint)frame;
    }

    private void Restore(Held each)
    {
        var texture = (TextureHandle*)each.Handle;
        if (each.Shown != each.Original && (nint)texture->Texture == each.Shown)
        {
            texture->Texture = (KernelTexture*)each.Original;
            ((KernelTexture*)each.Shown)->DecRef();
        }
        else if (each.Shown != each.Original)
        {
            ((KernelTexture*)each.Original)->DecRef();
        }

        held.Remove(each.Handle);
        texture->ResourceHandle.DecRef();
    }

    // Penumbra may name the resource by the file it read rather than the game path, so either is recognised.
    private string? DigestOf(TextureHandle* texture)
    {
        ReadOnlySpan<byte> name = texture->ResourceHandle.FileName;
        var text = Encoding.UTF8.GetString(name);
        return pictureFiles.DigestOf(text) ?? pictureFiles.DigestOfFile(text);
    }
}
