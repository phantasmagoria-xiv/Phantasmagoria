using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// What the flash limiter is doing on this computer. It is only ever reported: nothing in the Studio switches it off.
internal sealed class LimiterShield(ClubKit club)
{
    private const string WhatItIs = "Runs on every viewer's own computer. It keeps brightness changes to a safe rate, whatever a scene asks for. This shows what it's doing on yours.";

    public void Draw(bool inWords)
    {
        var limiter = club.Limiter;
        var working = limiter.IsSmoothing || limiter.LightsHeldBack > 0;
        var says = $"Flash limiter, always on: {club.LimiterSays}";
        if (!inWords)
        {
            ImGui.AlignTextToFramePadding();
            Kit.Icon(FontAwesomeIcon.ShieldAlt, working ? Palette.Caution : Palette.Good);
            Kit.Tip($"{says}\n{WhatItIs}");
            return;
        }

        Kit.Icon(FontAwesomeIcon.ShieldAlt, working ? Palette.Caution : Palette.Good);
        ImGui.SameLine();
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(working ? Palette.Caution : Palette.Muted, says);
        ImGui.PopTextWrapPos();
        Kit.Tip(WhatItIs);
    }
}
