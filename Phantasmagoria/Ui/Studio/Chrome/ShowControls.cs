using Dalamud.Interface;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// The controls that bring the whole stage back while a show runs: Stop all, the blackout, and Reset to base.
internal sealed class ShowControls(ShowMaster master)
{
    // How much narrower the three are as icons alone.
    public float WidthOfTheirWords =>
        Kit.IconTextButtonWidth(FontAwesomeIcon.Stop, "Stop all")
        + Kit.IconTextButtonWidth(FontAwesomeIcon.Moon, master.IsDark ? "Lights on" : "Blackout")
        + Kit.IconTextButtonWidth(FontAwesomeIcon.History, "Reset to base")
        - Kit.IconButtonWidth * 3f;

    public void Draw(ChromeRoom room)
    {
        var whyNotRelease = master.WhyNotRelease;
        room.Next(Kit.IconTextButtonWidth(FontAwesomeIcon.Stop, "Stop all"));
        if (Kit.IconTextOrIconButton(room.Roomy, FontAwesomeIcon.Stop, "Stop all", "Stops every cue at once for everyone. The scene snaps back to how it was built.", whyNotRelease, colour: Palette.Base, fill: Palette.Bad))
        {
            master.StopAll();
        }

        var isDark = master.IsDark;
        var label = isDark ? "Lights on" : "Blackout";
        room.Next(Kit.IconTextButtonWidth(FontAwesomeIcon.Moon, label));
        if (Kit.IconTextOrIconButton(room.Roomy, isDark ? FontAwesomeIcon.Sun : FontAwesomeIcon.Moon, label, ShowMaster.BlackoutTip(isDark), master.WhyNoBlackout, fill: Palette.Faded(isDark ? Palette.Caution : Palette.Bad, 0.5f)))
        {
            master.BlackoutOrLightsUp();
        }

        room.Next(Kit.IconTextButtonWidth(FontAwesomeIcon.History, "Reset to base"));
        if (Kit.IconTextOrIconButton(room.Roomy, FontAwesomeIcon.History, "Reset to base", $"Stops every cue and fades the scene back to how it was built over {master.FadeSeconds:0.0} s. The fade time is set on the cue pad.", whyNotRelease))
        {
            master.ResetToBase();
        }
    }
}
