using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

// The player's standing choices about what may be shown to them, drawn the same way wherever they are offered.
internal static class ConsentChoices
{
    public static readonly string FlashingWarning =
        "Photosensitivity warning: flashing and strobing lights can trigger seizures in people with photosensitive epilepsy. "
        + "Leave this off if that could be you or anyone who watches your screen. While it's off, strobes stay steady and hard-edged chases fade instead of snapping. "
        + $"Even when it's on, Phantasmagoria always limits flashes to at most {FlashLimiter.MostFlashesPerSecond} a second. That limit can't be turned off.";

    private static readonly (Joining Choice, string Label, string Meaning)[] AtPublicVenues =
    [
        (Joining.Ask, "Ask the first time at each venue (recommended)", "You're asked once at each venue. After you join one, it won't ask again."),
        (Joining.Always, "Always join", "Every venue that's open to everyone shows you its scene without asking. It can still only change the kinds of things you allow above."),
        (Joining.Never, "Never", "Venues that are open to everyone won't show you anything and won't ask. Venues run by groups you're in still ask."),
    ];

    public static string NameOf(SceneKind kind) => kind switch
    {
        SceneKind.Environment => "Sky, fog and ambient light",
        SceneKind.TimeAndWeather => "Time of day and weather",
        SceneKind.Furnishings => "Furnishings",
        SceneKind.Lights => "Lights",
        SceneKind.Effects => "Effects",
        SceneKind.Blocking => "Let scenes block where I can walk",
        SceneKind.Pictures => "Pictures the hosts uploaded",
        SceneKind.Models => "Models the hosts uploaded",
        SceneKind.Text => "Text signs",
        SceneKind.Flashing => "Flashing and strobing lights",
        _ => kind.ToString(),
    };

    public static void DrawGrants(ConsentGate consent, bool sideBySide = false)
    {
        var isSecondOfAPair = false;
        foreach (var kind in Grants.Kinds)
        {
            if (kind == SceneKind.Flashing)
            {
                ImGui.Spacing();
            }
            else if (sideBySide)
            {
                if (isSecondOfAPair)
                {
                    ImGui.SameLine(ImGui.GetContentRegionAvail().X / 2f);
                }

                isSecondOfAPair = !isSecondOfAPair;
            }

            var allowed = consent.Book.Grants.Allows(kind);
            if (ImGui.Checkbox(NameOf(kind), ref allowed))
            {
                consent.Grant(kind, allowed);
            }

            if (kind == SceneKind.Pictures)
            {
                Kit.Tip("Images a venue's own hosts uploaded: posters, pictures on furnishings and models, and pictures their lights throw. When it's off, posters are left out, furnishings and models stand plain, and lights still shine, plain or with a pattern from the game itself.");
            }

            if (kind == SceneKind.Models)
            {
                Kit.Tip("3D models a venue's own hosts uploaded. When it's off, they're left out of the scene.");
                DrawAdult(consent, consent.Book.Grants.Pictures || allowed);
            }

            if (kind == SceneKind.Text)
            {
                Kit.Tip("Words the hosts place in the world as signs. When it's off, they're left out of the scene.");
            }

            if (kind == SceneKind.Blocking)
            {
                Kit.Tip("When this is on, furnishings their hosts made solid stop you like real ones would. When it's off, you walk through everything a scene places. Scenes you can edit always follow their own settings.");
            }
        }

        Kit.Notice(FontAwesomeIcon.ExclamationTriangle, FlashingWarning, Palette.Caution);
    }

    // Adult content from the workshop is a choice of its own, under pictures and models. Lantern still keeps it from anyone not confirmed as an adult.
    private static void DrawAdult(ConsentGate consent, bool uploadsAllowed)
    {
        using var indent = ImRaii.PushIndent();
        var adult = consent.Book.Grants.Adult;
        using (ImRaii.Disabled(!uploadsAllowed))
        {
            if (ImGui.Checkbox("Display Adult Content", ref adult))
            {
                consent.GrantAdult(adult);
            }
        }

        Kit.Tip("Pictures and models their creators marked as adult content. They're only shown if your Lantern account is confirmed as an adult, whatever this says. To get confirmed, ask an operator on the Discord server.");
    }

    public static void DrawPublicVenues(ConsentGate consent)
    {
        var chosen = consent.Book.PublicVenues;
        foreach (var (choice, label, meaning) in AtPublicVenues)
        {
            if (ImGui.RadioButton(label, chosen == choice))
            {
                consent.AtPublicVenues(choice);
            }

            Kit.Tip(meaning);
        }

        Kit.MutedWrapped(AtPublicVenues.First(offered => offered.Choice == chosen).Meaning);
    }
}
