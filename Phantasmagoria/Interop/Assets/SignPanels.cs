using System.Collections.Concurrent;
using System.Numerics;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Text;

namespace Phantasmagoria.Interop.Assets;

// Signs are painted from the game's own fonts on another thread, then written as textures for the poster panel.
// Each drawing is painted once. Its size in yalms is known once it is.
internal sealed class SignPanels(IDataManager data, PictureTextures pictureFiles, IPluginLog log)
{
    private static readonly Dictionary<TextFont, string> Descriptors = new()
    {
        [TextFont.Axis] = "AXIS_36",
        [TextFont.Jupiter] = "Jupiter_46",
        [TextFont.TrumpGothic] = "TrumpGothic_68",
        [TextFont.Miedinger] = "MiedingerMid_36",
    };

    private readonly ConcurrentDictionary<string, Task<PaintedSign?>> painting = new();
    private readonly ConcurrentDictionary<TextFont, GameFont?> fonts = new();
    private readonly ConcurrentDictionary<int, ushort[]?> pages = new();

    // The panel's size at a scale of one, once painted and written, with the letters alone too if they light
    // themselves. Until then, nothing.
    public Vector2? YalmsOf(TextSign sign)
    {
        var whole = Painted(sign, sign.Drawing, lettersOnly: false);
        return whole is { } done && (!sign.LightsItself || Painted(sign, sign.LitDrawing, lettersOnly: true) is not null) ? done.Yalms : null;
    }

    public PaintedSign? Preview(TextSign sign, bool lettersOnly = false) => FontOf(sign.Font) is { } font ? SignPainter.Paint(sign, font, lettersOnly) : null;

    private PaintedSign? Painted(TextSign sign, string drawing, bool lettersOnly)
    {
        var painted = painting.GetOrAdd(drawing, _ => Task.Run(() => Paint(sign, drawing, lettersOnly)));
        return painted.IsCompletedSuccessfully && painted.Result is { } done && pictureFiles.FileOf(drawing) is { IsCompletedSuccessfully: true } ? done : null;
    }

    private PaintedSign? Paint(TextSign sign, string drawing, bool lettersOnly)
    {
        try
        {
            if (Preview(sign, lettersOnly) is not { } painted)
            {
                log.Warning("The game's {Font} font could not be read for a sign", sign.Font);
                return null;
            }

            pictureFiles.Drawn(drawing, painted);
            return painted;
        }
        catch (Exception failure)
        {
            log.Warning(failure, "A sign could not be painted");
            return null;
        }
    }

    private GameFont? FontOf(TextFont font) => fonts.GetOrAdd(font, chosen =>
        data.GetFile($"common/font/{Descriptors[chosen]}.fdt")?.Data is { } descriptor
            ? GameFont.Read(descriptor, page => pages.GetOrAdd(page, number => data.GetFile($"common/font/font{number + 1}.tex")?.Data is { } texture ? GameFont.AtlasOf(texture) : null))
            : null);
}
