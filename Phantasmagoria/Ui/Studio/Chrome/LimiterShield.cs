using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// What the flash limiter is doing on this computer. Here it is only reported: the viewer sets it with their other choices.
internal sealed class LimiterShield(ClubKit club)
{
    private const string WhatItIs = "Each viewer's own cap on flashes a second, for their view only. Set it under Limit flashing in Safety settings.";

    public void Draw(bool inWords)
    {
        var limiter = club.Limiter;
        var working = limiter.IsSmoothing || limiter.LightsHeldBack > 0;
        var limit = club.FlashLimit;
        var says = limit.IsOn ? $"Flash limit, {limit.FlashesPerSecond} a second: {club.LimiterSays}" : "Flash limit: off";
        if (!inWords)
        {
            ImGui.AlignTextToFramePadding();
            Kit.Icon(FontAwesomeIcon.ShieldAlt, working ? Palette.Caution : limit.IsOn ? Palette.Good : Palette.Muted);
            Kit.Tip($"{says}\n{WhatItIs}");
            return;
        }

        Kit.Icon(FontAwesomeIcon.ShieldAlt, working ? Palette.Caution : limit.IsOn ? Palette.Good : Palette.Muted);
        ImGui.SameLine();
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(working ? Palette.Caution : Palette.Muted, says);
        ImGui.PopTextWrapPos();
        Kit.Tip(WhatItIs);
    }
}
