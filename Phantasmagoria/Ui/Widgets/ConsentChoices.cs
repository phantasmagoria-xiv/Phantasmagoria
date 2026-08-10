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
        + "Leave this off if that could be you or anyone who watches your screen. While it's off, strobes stay steady and sharp chases fade instead of snapping. "
        + $"Even when it's on, Phantasmagoria limits flashes to at most {FlashLimiter.MostFlashesPerSecond} a second. That limit can't be turned off.";

    private static readonly (Joining Choice, string Label, string Meaning)[] AtPublicVenues =
    [
        (Joining.Ask, "Ask once per venue (recommended)", "Asked once at each venue."),
        (Joining.Always, "Always join", "Public venues show their scene without asking, within what you allow above."),
        (Joining.Never, "Never", "Public venues show nothing. Your groups' venues still ask."),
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
                Kit.Tip("Posters, and pictures on furnishings, models and lights. Off: posters hidden, the rest plain.");
            }

            if (kind == SceneKind.Models)
            {
                DrawAdult(consent, consent.Book.Grants.Pictures || allowed);
            }

            if (kind == SceneKind.Blocking)
            {
                Kit.Tip("Off: you walk through everything a scene places. Scenes you can edit use their own settings.");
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

        Kit.Tip("Pictures and models their creators marked as adult content. They only show if your Lantern account is confirmed as an adult, even with this on. To get confirmed, ask an operator on the Discord server.");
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
