using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;

namespace Phantasmagoria.Ui.Widgets;

// Draws the game's own icons by number. A number the game has no picture for draws nothing.
internal sealed class GameIcon(ITextureProvider textures)
{
    private readonly Dictionary<uint, bool> known = [];

    public bool Exists(uint iconId)
    {
        if (!known.TryGetValue(iconId, out var exists))
        {
            exists = iconId > 0 && textures.TryGetIconPath(new GameIconLookup(iconId), out _);
            known[iconId] = exists;
        }

        return exists;
    }

    public void Draw(uint iconId, float side)
    {
        if (Exists(iconId))
        {
            ImGui.Image(textures.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty().Handle, new Vector2(side, side));
        }
        else
        {
            ImGui.Dummy(new Vector2(side, side));
        }
    }

    public void DrawAt(Vector2 corner, uint iconId, float side)
    {
        if (Exists(iconId))
        {
            ImGui.GetWindowDrawList().AddImage(
                textures.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty().Handle,
                corner,
                corner + new Vector2(side, side));
        }
    }
}
