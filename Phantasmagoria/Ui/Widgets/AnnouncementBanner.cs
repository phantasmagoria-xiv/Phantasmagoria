using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

internal static class AnnouncementBanner
{
    public static void Draw(LanternLink lantern)
    {
        foreach (var announcement in lantern.Announcements)
        {
            var (icon, colour) = LookOf(announcement.Tone);
            using var id = ImRaii.PushId($"announcement{announcement.Id}");
            var closeWidth = Kit.IconButtonWidth + ImGui.GetStyle().ItemSpacing.X;
            ImGui.BeginGroup();
            Kit.Icon(icon, colour);
            ImGui.SameLine();
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + MathF.Max(ImGui.GetContentRegionAvail().X - closeWidth, 1f));
            ImGui.TextColored(colour, announcement.Message);
            ImGui.PopTextWrapPos();
            ImGui.EndGroup();
            ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - Kit.IconButtonWidth);
            if (Kit.IconButton(FontAwesomeIcon.Times, "Put this away until the next time the game starts", bare: true))
            {
                lantern.PutAway(announcement);
            }
        }
    }

    public static string ChatLine(Announcement announcement) => announcement.Tone switch
    {
        AnnouncementTone.Outage => $"Phantasmagoria service outage: {announcement.Message}",
        AnnouncementTone.Caution => $"Phantasmagoria service notice: {announcement.Message}",
        _ => $"Phantasmagoria: {announcement.Message}",
    };

    private static (FontAwesomeIcon Icon, Vector4 Colour) LookOf(AnnouncementTone tone) => tone switch
    {
        AnnouncementTone.Outage => (FontAwesomeIcon.ExclamationCircle, Palette.Bad),
        AnnouncementTone.Caution => (FontAwesomeIcon.ExclamationTriangle, Palette.Caution),
        _ => (FontAwesomeIcon.InfoCircle, Palette.Cool),
    };
}
