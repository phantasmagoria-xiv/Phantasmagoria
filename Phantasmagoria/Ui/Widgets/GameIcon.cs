using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;

namespace Phantasmagoria.Ui.Widgets;

internal sealed class GameIcon(ITextureProvider textures)
{
    public void Draw(uint iconId, float side) =>
        ImGui.Image(textures.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty().Handle, new Vector2(side, side));

    public void DrawAt(Vector2 corner, uint iconId, float side) =>
        ImGui.GetWindowDrawList().AddImage(
            textures.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty().Handle,
            corner,
            corner + new Vector2(side, side));
}
