using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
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
        + "Leave this off if that could be you or anyone who watches your screen. While it is off, strobes hold steady and hard-edged chases fade instead of snapping. "
        + $"Even when it is on, Phantasmagoria always limits flashes to at most {FlashLimiter.MostFlashesPerSecond} a second.";

    private static readonly (Joining Choice, string Label, string Meaning)[] AtPublicVenues =
    [
        (Joining.Ask, "Ask the first time at each venue (recommended)", "You are asked once at each venue. After you join one, it does not ask again."),
        (Joining.Always, "Always join", "Every venue open to everyone shows you its scene without asking, within the kinds you allow above."),
        (Joining.Never, "Never", "Venues open to everyone show you nothing and do not ask. Venues of groups you belong to still ask."),
    ];

    public static string NameOf(SceneKind kind) => kind switch
    {
        SceneKind.Environment => "Sky, fog and light of the place",
        SceneKind.TimeAndWeather => "Time of day and weather",
        SceneKind.Furnishings => "Furnishings",
        SceneKind.Lights => "Lights",
        SceneKind.Effects => "Effects",
        SceneKind.Flashing => "Flashing and strobing lights",
        _ => kind.ToString(),
    };

    public static void DrawGrants(ConsentGate consent)
    {
        foreach (var kind in Grants.Kinds)
        {
            if (kind == SceneKind.Flashing)
            {
                ImGui.Spacing();
            }

            var allowed = consent.Book.Grants.Allows(kind);
            if (ImGui.Checkbox(NameOf(kind), ref allowed))
            {
                consent.Grant(kind, allowed);
            }
        }

        Kit.Notice(FontAwesomeIcon.ExclamationTriangle, FlashingWarning, Palette.Caution);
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
