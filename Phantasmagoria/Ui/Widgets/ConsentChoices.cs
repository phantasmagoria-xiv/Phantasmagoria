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
        "Photosensitivity warning: flashing lights can trigger seizures in people with photosensitive epilepsy. "
        + "Off: strobes stay steady and chases fade. On: no limit unless you turn on Limit flashing below.";

    private static readonly (Joining Choice, string Label, string Meaning)[] AtPublicVenues =
    [
        (Joining.Ask, "Ask once per stage (recommended)", "Asked once at each stage."),
        (Joining.Always, "Always join", "Public stages show their scene without asking, within what you allow above."),
        (Joining.Never, "Never", "Public stages show nothing. Your groups' stages still ask."),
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
        DrawFlashLimit(consent);
    }

    // A group's own grants stand in for the usual ones at its venues alone. Adult content stays the one choice for every group.
    public static void DrawGroupGrants(ConsentGate consent, Guid troupeId)
    {
        var own = consent.Book.ChoiceAbout(troupeId).Grants;
        var custom = own is not null;
        if (ImGui.Checkbox("Choose for this group", ref custom))
        {
            consent.GrantFrom(troupeId, custom ? consent.Book.Grants with { Adult = false } : null);
        }

        Kit.Tip("On: only what you tick here, for this group's stages. Off: your usual choices.");
        var grants = own ?? consent.Book.Grants;
        using var disabled = ImRaii.Disabled(own is null);
        foreach (var kind in Grants.Kinds)
        {
            var allowed = grants.Allows(kind);
            if (ImGui.Checkbox(NameOf(kind), ref allowed))
            {
                consent.GrantFrom(troupeId, grants.With(kind, allowed));
            }

            if (kind == SceneKind.Flashing)
            {
                Kit.Tip(FlashingWarning);
            }
        }
    }

    // The player's own cap, for their view alone: nothing about it is sent to a venue.
    private static void DrawFlashLimit(ConsentGate consent)
    {
        var limited = consent.Book.LimitsFlashing;
        var most = consent.Book.FlashesPerSecond;
        if (ImGui.Checkbox("Limit flashing", ref limited))
        {
            consent.LimitFlashing(limited, most);
        }

        Kit.Tip("Caps flashes a second in lights, effects, grades and moving pictures. Lightning is dropped under 3. Your view only.");
        if (!limited)
        {
            return;
        }

        using var indent = ImRaii.PushIndent();
        ImGui.SetNextItemWidth(Math.Min(ImGui.GetContentRegionAvail().X, 220f * Kit.Scale));
        if (ImGui.SliderInt("##flashes-a-second", ref most, FlashLimit.Fewest, FlashLimit.Most, most == 1 ? "%d flash a second" : "%d flashes a second"))
        {
            consent.LimitFlashing(true, most);
        }

        Kit.Tip("3 is the usual guideline.");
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

        Kit.Tip("Pictures and models marked adult. Needs an adult-confirmed account: get the adult role on the Discord server, then sign in on the website again.");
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
