using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Onboarding;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui;

// The first-run walk through linking, the character, consent and hosting. Every step shows where things stand as they change.
internal sealed class SetupWindow : ThemedWindow
{
    private const int NameLength = 32;
    private static readonly TimeSpan RecheckEvery = TimeSpan.FromSeconds(20);

    private readonly SetupStore store;
    private readonly LanternLink link;
    private readonly ConsentGate consent;
    private readonly HouseVouching vouching;
    private readonly Action openStudio;
    private SetupStep step;
    private bool hasBeenOffered;
    private string pluginName = string.Empty;
    private DateTime lastChecked = DateTime.MinValue;

    public SetupWindow(SetupStore store, LanternLink link, ConsentGate consent, HouseVouching vouching, IPluginLog log, Action openStudio)
        : base("Phantasmagoria — setup###phantasmagoria-setup", log, ImGuiWindowFlags.NoCollapse)
    {
        this.store = store;
        this.link = link;
        this.consent = consent;
        this.vouching = vouching;
        this.openStudio = openStudio;
        Size = new Vector2(640f, 540f);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(520f, 400f) };
    }

    private SetupFacts Facts => new(link.State == LinkState.Linked, link.Me?.Account.Verified, link.CharacterIsAdded);

    // Called every frame until it is settled, once for each time the plugin loads.
    public void OfferOnFirstRun()
    {
        if (hasBeenOffered)
        {
            return;
        }

        switch (SetupGuide.Offer(store.Record, Facts))
        {
            case SetupOffer.Wait:
                return;
            case SetupOffer.Open:
                IsOpen = true;
                break;
            default:
                store.Finish();
                break;
        }

        hasBeenOffered = true;
    }

    public override void OnOpen()
    {
        hasBeenOffered = true;
        step = SetupGuide.StartingStep(store.Record, Facts);
    }

    // However it is closed, setup does not come back unasked.
    public override void OnClose() => store.Finish();

    protected override void DrawContents()
    {
        var facts = Facts;
        DrawTheSteps(facts);
        ImGui.Spacing();

        var footerHeight = ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y * 2f;
        using (var page = ImRaii.Child("step", new Vector2(0f, -footerHeight), false))
        {
            if (page)
            {
                DrawTheStep(facts);
            }
        }

        ImGui.Separator();
        DrawTheFooter(facts);
    }

    private static string TitleOf(SetupStep step) => step switch
    {
        SetupStep.Welcome => "Welcome",
        SetupStep.Link => "Link this plugin",
        SetupStep.Character => "Your account and character",
        SetupStep.Consent => "What you are willing to see",
        SetupStep.Hosting => "Do you host?",
        _ => "Done",
    };

    private static string ShortTitleOf(SetupStep step) => step switch
    {
        SetupStep.Link => "Link",
        SetupStep.Character => "Character",
        SetupStep.Consent => "Consent",
        SetupStep.Hosting => "Hosting",
        _ => TitleOf(step),
    };

    private void DrawTheSteps(SetupFacts facts)
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var width = MathF.Max(1f, (ImGui.GetContentRegionAvail().X - spacing * (SetupGuide.Steps.Count - 1)) / SetupGuide.Steps.Count);
        var barHeight = Kit.Scaled(4f);
        var height = barHeight + ImGui.GetTextLineHeightWithSpacing();
        var canvas = ImGui.GetWindowDrawList();
        foreach (var shown in SetupGuide.Steps)
        {
            if (shown != SetupStep.Welcome)
            {
                ImGui.SameLine();
            }

            var corner = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton($"step-{shown}", new Vector2(width, height)))
            {
                step = shown;
            }

            var standing = SetupGuide.StandingOf(shown, step, facts);
            var colour = standing switch
            {
                StepStanding.Current => Palette.Accent,
                StepStanding.Complete => Palette.Good,
                StepStanding.Missing => Palette.Caution,
                _ => ImGui.IsItemHovered() ? Palette.Muted : Palette.Border,
            };
            canvas.AddRectFilled(corner, corner + new Vector2(width, barHeight), Palette.Packed(colour), barHeight / 2f);
            canvas.AddText(
                corner + new Vector2(0f, barHeight + ImGui.GetStyle().ItemSpacing.Y / 2f),
                Palette.Packed(standing == StepStanding.Current ? Palette.Text : Palette.Muted),
                $"{(int)shown + 1}  {ShortTitleOf(shown)}");
            Kit.Tip(standing switch
            {
                StepStanding.Missing => $"{TitleOf(shown)}: not done yet.",
                StepStanding.Complete => $"{TitleOf(shown)}: done.",
                _ => TitleOf(shown),
            });
        }
    }

    private void DrawTheStep(SetupFacts facts)
    {
        Kit.Heading($"Step {(int)step + 1} of {SetupGuide.Steps.Count} · {TitleOf(step)}");
        ImGui.Spacing();
        switch (step)
        {
            case SetupStep.Welcome:
                DrawWelcome();
                break;
            case SetupStep.Link:
                DrawLinking();
                break;
            case SetupStep.Character:
                DrawTheCharacter(facts);
                break;
            case SetupStep.Consent:
                DrawConsent();
                break;
            case SetupStep.Hosting:
                DrawHosting();
                break;
            default:
                DrawTheSummary(facts);
                break;
        }
    }

    private void DrawTheFooter(SetupFacts facts)
    {
        var isLast = step == SetupStep.Done;
        if (!isLast && Kit.Button("I'll do this later", "Closes setup. Come back to it with \"/phantasm setup\" or from Settings."))
        {
            IsOpen = false;
        }

        var next = isLast ? "Close" : SetupGuide.IsComplete(step, facts) ? "Next" : "Skip this step";
        var style = ImGui.GetStyle();
        var nextWidth = Kit.IconTextButtonWidth(FontAwesomeIcon.ArrowRight, next);
        var backWidth = Kit.ButtonWidth("Back");
        var right = ImGui.GetWindowContentRegionMax().X - nextWidth - backWidth - style.ItemSpacing.X;
        if (isLast)
        {
            ImGui.SetCursorPosX(right);
        }
        else
        {
            ImGui.SameLine(right);
        }

        if (Kit.Button("Back", whyNot: step == SetupStep.Welcome ? "This is the first step." : null))
        {
            step = SetupGuide.Before(step);
        }

        ImGui.SameLine();
        if (!Kit.IconTextButton(isLast ? FontAwesomeIcon.Check : FontAwesomeIcon.ArrowRight, next, colour: Palette.Base, fill: Palette.Accent))
        {
            return;
        }

        if (isLast)
        {
            IsOpen = false;
        }
        else
        {
            step = SetupGuide.After(step);
        }
    }

    private static void DrawWelcome()
    {
        ImGui.TextWrapped("Phantasmagoria lets the hosts of a roleplay venue dress their house and yard for their guests: furnishings, lights, effects, sky and weather that exist only for the people who chose to see them.");
        ImGui.Spacing();
        ImGui.TextWrapped("Nothing is shown to you unless you join a venue, and then only the kinds of change you allow. Only what you see is affected, and nothing is shown in combat, duties, cutscenes or PvP.");
        ImGui.Spacing();
        Kit.Notice(
            FontAwesomeIcon.PowerOff,
            "\"/phantasm off\" restores the real world at once, anywhere: everything Phantasmagoria shows you is removed. \"/phantasm on\" allows scenes again. The same control is in Settings, on the Safety tab, and in the studio's toolbar.",
            Palette.Caution);
        ImGui.Spacing();
        Kit.MutedWrapped("The next steps link this plugin to Lantern, the service that carries a venue's scene to its guests, and ask what you are willing to see. You can stop at any point.");
    }

    private void DrawLinking()
    {
        switch (link.State)
        {
            case LinkState.Unlinked:
                ImGui.TextWrapped("Linking opens the Phantasmagoria website in your browser. Sign in there with Discord and approve the code this window will show. No password is typed into the game.");
                ImGui.Spacing();
                Row(false, "This plugin is not linked yet.");
                ImGui.SetNextItemWidth(Kit.Scaled(220f));
                ImGui.InputTextWithHint("##plugin-name", "Name for this computer, e.g. Home", ref pluginName, NameLength);
                Kit.Tip("How the Phantasmagoria website lists this installation, so you can tell your computers apart. It can be left empty.");
                ImGui.SameLine();
                if (Kit.IconTextButton(FontAwesomeIcon.Link, "Link this plugin", colour: Palette.Base, fill: Palette.Accent))
                {
                    link.BeginLinking(pluginName);
                }

                break;
            case LinkState.AwaitingApproval:
                DrawTheCodeToApprove();
                break;
            default:
                Row(true, link.Me is { } me ? $"Linked as {me.Account.DisplayName} ({me.Account.Handle})." : "Linked. Reaching Lantern for your account…");
                Kit.MutedWrapped("This plugin stays linked until you unlink it in Settings, on the Lantern tab.");
                break;
        }

        DrawTheLastProblem();
    }

    private void DrawTheCodeToApprove()
    {
        if (link.CodeToApprove is not { } code)
        {
            Row(null, "Asking Lantern for a code…");
        }
        else
        {
            ImGui.TextWrapped("The Phantasmagoria website has opened in your browser. Sign in there and approve this code:");
            ImGui.Spacing();
            ImGui.SetWindowFontScale(1.6f);
            ImGui.TextColored(Palette.Accent, code);
            ImGui.SetWindowFontScale(1f);
            ImGui.Spacing();
            Row(null, "Waiting for you to approve the code. This step finishes by itself a few seconds after you do.");
            if (Kit.IconTextButton(FontAwesomeIcon.ExternalLinkAlt, "Open the approval page", whyNot: link.ApprovalPage is null ? "Lantern has not given a page to open yet." : null))
            {
                link.OpenApprovalPage();
            }

            ImGui.SameLine();
        }

        if (ImGui.Button("Cancel linking"))
        {
            link.Unlink();
        }
    }

    private void DrawTheCharacter(SetupFacts facts)
    {
        ImGui.TextWrapped("Venues that are open to everyone show only to verified players, and Lantern hears where you are only for a character you added. Both are done on the Phantasmagoria website.");
        ImGui.Spacing();
        if (!facts.IsLinked)
        {
            Row(false, "Link this plugin first, in step 2.");
            return;
        }

        Row(facts.IsVerified, facts.IsVerified switch
        {
            true => "Your account is verified.",
            false => "Your account is not verified yet. On the Phantasmagoria website, prove on the Lodestone that a character is yours.",
            null => "Asking Lantern about your account…",
        });
        Row(facts.CharacterIsAdded, facts.CharacterIsAdded switch
        {
            true => "This character is added to your account.",
            false => "This character is not added to your account. Until it is, nothing is shared and Lantern is told nothing while you play it.",
            null => link.IsPlayingACharacter ? "Asking Lantern about this character…" : "Log in to a character to see whether it is added.",
        });
        ImGui.Spacing();
        if (Kit.IconTextButton(FontAwesomeIcon.ExternalLinkAlt, "Open the Phantasmagoria website", "Opens the Phantasmagoria website in your browser, where you verify on the Lodestone and add characters."))
        {
            link.OpenLightbox();
        }

        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.Sync, "Check again", "Ask Lantern again now. While something is missing, this step also asks by itself every few seconds."))
        {
            CheckAgain();
        }

        if (!SetupGuide.IsComplete(SetupStep.Character, facts) && DateTime.UtcNow - lastChecked >= RecheckEvery)
        {
            CheckAgain();
        }

        DrawTheLastProblem();
    }

    private void CheckAgain()
    {
        lastChecked = DateTime.UtcNow;
        link.Refresh();
    }

    private void DrawConsent()
    {
        ImGui.TextWrapped("A venue you have joined may change only the kinds you allow here. These choices are kept on this computer and apply everywhere.");
        ImGui.Spacing();
        ConsentChoices.DrawGrants(consent);
        ImGui.Spacing();
        Kit.Heading("Venues open to everyone");
        ImGui.TextWrapped("A venue of a group you belong to asks on each visit, unless you tell it otherwise there. For venues that are open to everyone:");
        ConsentChoices.DrawPublicVenues(consent);
    }

    private void DrawHosting()
    {
        ImGui.TextWrapped("This step is only for people who run a venue. If you are a guest, leave it off and go on.");
        ImGui.Spacing();
        vouching.DrawToggle();
        Kit.MutedWrapped(HouseVouching.Explanation);
        ImGui.Spacing();
        vouching.DrawResults();
        ImGui.Spacing();
        ImGui.TextWrapped("Creating a group and registering a venue are done on the Phantasmagoria website. The studio, where you dress the house, opens with \"/phantasm studio\".");
        if (Kit.IconTextButton(FontAwesomeIcon.ExternalLinkAlt, "Open the Phantasmagoria website"))
        {
            link.OpenLightbox();
        }
    }

    private void DrawTheSummary(SetupFacts facts)
    {
        var missing = SetupGuide.Missing(facts);
        ImGui.TextWrapped(missing.Count == 0
            ? "Everything is set. Visit a venue and its playbill will ask whether you would like to join."
            : "Setup can be finished later. This is what is still missing:");
        ImGui.Spacing();
        Row(facts.IsLinked, facts.IsLinked ? "This plugin is linked." : "This plugin is not linked: nothing can be shown to you or shared by you.");
        if (facts.IsLinked)
        {
            Row(facts.IsVerified, facts.IsVerified == true ? "Your account is verified." : "Your account is not verified: venues open to everyone will not show to you.");
            Row(facts.CharacterIsAdded, facts.CharacterIsAdded == true ? "This character is added." : "This character is not added: nothing is shown or shared while you play it.");
        }

        var grants = consent.Book.Grants;
        var withheld = Grants.Kinds.Where(kind => kind != SceneKind.Flashing && !grants.Allows(kind)).Select(ConsentChoices.NameOf).ToArray();
        Row(true, withheld.Length == 0 ? "You allow every kind of change at venues you join." : $"You withhold: {string.Join(", ", withheld)}.");
        Row(true, grants.Flashing ? $"Flashing lights are allowed, at most {FlashLimiter.MostFlashesPerSecond} a second." : "Flashing lights are off: strobes hold steady for you.");
        Row(true, consent.Book.PublicVenues switch
        {
            Joining.Always => "Venues open to everyone: always join.",
            Joining.Never => "Venues open to everyone: never.",
            _ => "Venues open to everyone: you are asked the first time at each.",
        });
        Row(true, link.Settings.VouchForHouses ? "The plugin vouches for your houses at each login." : "The plugin does not vouch for houses. Hosts can turn this on in Settings.");
        ImGui.Spacing();
        foreach (var undone in missing)
        {
            if (ImGui.Button($"Go to step {(int)undone + 1}: {TitleOf(undone)}"))
            {
                step = undone;
            }
        }

        if (FrontDoor.MayDressAVenue(link.Me) && Kit.IconTextButton(FontAwesomeIcon.PaintBrush, "Open the studio", "Where a venue's hosts dress their house and yard."))
        {
            openStudio();
            IsOpen = false;
        }

        ImGui.Spacing();
        Kit.MutedWrapped("\"/phantasm setup\" opens this again. \"/phantasm off\" restores the real world at once.");
    }

    private void DrawTheLastProblem()
    {
        if (link.LastProblem is { } problem)
        {
            ImGui.Spacing();
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, problem, Palette.Bad);
        }
    }

    // One line of standing: done, not done, or still being asked about.
    private static void Row(bool? standing, string text)
    {
        var (icon, colour) = standing switch
        {
            true => (FontAwesomeIcon.CheckCircle, Palette.Good),
            false => (FontAwesomeIcon.TimesCircle, Palette.Caution),
            null => (FontAwesomeIcon.Hourglass, Palette.Muted),
        };
        Kit.Icon(icon, colour);
        ImGui.SameLine();
        ImGui.TextWrapped(text);
    }
}
