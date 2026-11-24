using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Onboarding;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui;

// The first-run walk through joining the Discord server, linking this device, adding the character and the standing choices. A step moves on by itself once it is done.
internal sealed class SetupWindow : ThemedWindow
{
    private const int NameLength = 32;
    private const string GroupsPage = "groups";
    private static readonly TimeSpan AddingTakesAtMost = TimeSpan.FromSeconds(5);
    private static readonly string GameSession = WhenTheGameStarted();

    private readonly SetupStore store;
    private readonly LanternLink link;
    private readonly ConsentGate consent;
    private readonly HouseVouching vouching;
    private readonly Action openStudio;
    private readonly Action openPlaybill;
    private readonly CacheFolderPicker cacheFolder;
    private SetupStep step;
    private SetupFacts seen = SetupFacts.Unlinked;
    private bool hasBeenOffered;
    private bool hasTriedLinking;
    private string deviceName = string.Empty;
    private string characterNickname = string.Empty;
    private DateTime askedToAdd = DateTime.MinValue;

    public SetupWindow(SetupStore store, LanternLink link, ConsentGate consent, HouseVouching vouching, CacheFolder cache, IPluginLog log, Action openStudio, Action openPlaybill)
        : base("Phantasmagoria — setup###phantasmagoria-setup", log, ImGuiWindowFlags.NoCollapse)
    {
        this.store = store;
        this.link = link;
        this.consent = consent;
        this.vouching = vouching;
        this.openStudio = openStudio;
        this.openPlaybill = openPlaybill;
        cacheFolder = new CacheFolderPicker(cache);
        Size = new Vector2(640f, 540f);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(520f, 400f) };
    }

    private SetupFacts Facts => new(link.State == LinkState.Linked, link.CharacterIsAdded, store.Record.JoinedDiscord);

    // Opens the invite to the service's own Discord server.
    public Action OpenDiscord { get; set; } = () => { };

    // Called every frame until it is settled, once for each time the plugin loads.
    public void OfferOnFirstRun()
    {
        if (hasBeenOffered)
        {
            return;
        }

        switch (SetupGuide.Offer(store.Record, Facts, GameSession))
        {
            case SetupOffer.Wait:
                return;
            case SetupOffer.Open:
                IsOpen = true;
                break;
            default:
                store.Keep(SetupGuide.AfterLeaving(store.Record, Facts, GameSession));
                break;
        }

        hasBeenOffered = true;
    }

    // Shown at the top of the other windows while setup is unfinished and closed.
    public void DrawReminder()
    {
        if (IsOpen || SetupGuide.Reminder(store.Record, Facts) is not { } reminder)
        {
            return;
        }

        Kit.Notice(FontAwesomeIcon.InfoCircle, reminder, Palette.Muted);
        if (Kit.Button("Finish setup", "Also: /phantasm setup"))
        {
            IsOpen = true;
        }

        ImGui.Separator();
    }

    public override void OnOpen()
    {
        base.OnOpen();
        hasBeenOffered = true;
        seen = Facts;
        step = SetupGuide.StartingStep(store.Record, seen);
    }

    public override void OnClose() => store.Keep(SetupGuide.AfterLeaving(store.Record, Facts, GameSession));

    protected override void DrawContents()
    {
        var facts = Facts;
        step = SetupGuide.Following(step, seen, facts);
        seen = facts;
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

    private static string WhenTheGameStarted()
    {
        using var game = Process.GetCurrentProcess();
        return game.StartTime.ToUniversalTime().ToString("O");
    }

    private static string TitleOf(SetupStep step) => step switch
    {
        SetupStep.Discord => "Join the Discord",
        SetupStep.Link => "Link this device",
        SetupStep.Character => "This character",
        SetupStep.Choices => "Your choices",
        SetupStep.Storage => "Downloads",
        _ => "Done",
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
            if (shown != SetupGuide.Steps[0])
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
                $"{(int)shown + 1}  {TitleOf(shown)}");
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
            case SetupStep.Discord:
                DrawDiscord(facts);
                break;
            case SetupStep.Link:
                DrawLinking();
                break;
            case SetupStep.Character:
                DrawTheCharacter(facts);
                break;
            case SetupStep.Choices:
                DrawTheChoices();
                break;
            case SetupStep.Storage:
                ImGui.TextWrapped("Where downloads are kept. The current folder suits most people.");
                ImGui.Spacing();
                cacheFolder.Draw();
                break;
            default:
                DrawTheSummary(facts);
                break;
        }
    }

    private void DrawTheFooter(SetupFacts facts)
    {
        var isLast = step == SetupStep.Done;
        var whatLaterMeans = facts.HasTheEssentials
            ? "Reopen with \"/phantasm setup\" or from Settings."
            : "A \"Finish setup\" reminder stays in the Playbill and Settings.";
        if (!isLast && Kit.Button("I'll do this later", whatLaterMeans))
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

        if (Kit.Button("Back", whyNot: step == SetupGuide.Steps[0] ? "First step." : null))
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
            step = SetupGuide.After(step, facts);
        }
    }

    private void DrawDiscord(SetupFacts facts)
    {
        ImGui.TextWrapped("Venue hosts change how their house and yard look, for guests who opt in. \"/phantasm off\" hides it all at once.");
        ImGui.Spacing();
        ImGui.TextWrapped("First, join the Discord server: only members can make an account.");
        ImGui.Spacing();
        if (facts.IsLinked)
        {
            Row(true, "Linked, so you're in.");
            return;
        }

        if (Kit.IconTextButton(FontAwesomeIcon.Users, "Join the Discord server", colour: Palette.Base, fill: Palette.Accent))
        {
            OpenDiscord();
            store.Keep(store.Record with { JoinedDiscord = true });
        }

        ImGui.SameLine();
        if (Kit.Button("I'm in it already"))
        {
            store.Keep(store.Record with { JoinedDiscord = true });
        }

        Kit.MutedWrapped("Got here through a partner server? Press \"I'm in it already\".");
    }

    private void DrawLinking()
    {
        switch (link.State)
        {
            case LinkState.Unlinked:
                DrawTheWayToLink();
                break;
            case LinkState.AwaitingApproval:
                DrawTheCodeToApprove();
                break;
            default:
                Row(true, link.Me is { } me ? $"Linked as {me.Account.DisplayName} ({me.Account.Handle})." : "Linked. Getting your account from Lantern…");
                Kit.MutedWrapped("Unlink in Settings, Lantern tab.");
                DrawTheLastProblem();
                break;
        }
    }

    private void DrawTheWayToLink()
    {
        ImGui.TextWrapped("Link this device to your Lantern account: the button opens the website. Sign in with Discord and press Link. No password in the game.");
        Kit.MutedWrapped(link.IsPlayingACharacter
            ? "Your current character is added as you link. Very new Discord accounts also need a Lodestone check."
            : "Log in to a character first. It's added as you link.");
        ImGui.Spacing();
        DrawPenumbra();
        ImGui.Spacing();
        var hasFailed = hasTriedLinking && link.LastProblem is not null;
        DrawTheLastProblem();
        if (Kit.IconTextButton(FontAwesomeIcon.Link, hasFailed ? "Try linking again" : "Link this device", "Opens the approval page in your browser.", colour: Palette.Base, fill: Palette.Accent))
        {
            StartLinking();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(Kit.Scaled(240f));
        ImGui.InputTextWithHint("##device-name", "Device name (optional)", ref deviceName, NameLength);
        Kit.Tip("Tells your computers apart on the website.");
    }

    private void StartLinking()
    {
        hasTriedLinking = true;
        link.BeginLinking(deviceName);
    }

    private void DrawTheCodeToApprove()
    {
        if (link.CodeToApprove is not { } code)
        {
            Row(null, "Asking Lantern for a code…");
        }
        else
        {
            ImGui.TextWrapped("In the browser, sign in, check it shows this code and press Link:");
            ImGui.Spacing();
            ImGui.SetWindowFontScale(1.8f);
            ImGui.TextColored(Palette.Accent, code);
            ImGui.SetWindowFontScale(1f);
            ImGui.Spacing();
            if (link.WaitsForTheLodestone)
            {
                Row(false, LinkClaim.WhyTheLodestone);
            }

            Row(null, "Waiting for approval in the browser…");
            Kit.MutedWrapped("No browser? Press \"Open the approval page\", or enter the code under Devices on the website. Never approve a code someone sent you.");
            ImGui.Spacing();
            if (Kit.IconTextButton(FontAwesomeIcon.Copy, "Copy the code"))
            {
                ImGui.SetClipboardText(code);
            }

            ImGui.SameLine();
            if (Kit.IconTextButton(FontAwesomeIcon.ExternalLinkAlt, "Open the approval page", whyNot: link.ApprovalPage is null ? "No page from Lantern yet." : null))
            {
                link.OpenApprovalPage();
            }

            ImGui.SameLine();
        }

        if (Kit.Button("Cancel", "Drops the code."))
        {
            hasTriedLinking = false;
            link.Unlink();
        }
    }

    private void DrawTheCharacter(SetupFacts facts)
    {
        if (!facts.IsLinked)
        {
            Row(false, "Link this device first.");
            if (Kit.Button("Go to linking"))
            {
                step = SetupStep.Link;
            }

            return;
        }

        switch (facts.CharacterIsAdded)
        {
            case true:
                Row(true, "Added to your account.");
                break;
            case false:
                ImGui.TextWrapped("Not added yet. Until then, nothing is shown, shared or sent to Lantern while you play it.");
                ImGui.Spacing();
                DrawTheWayToAddTheCharacter();
                break;
            default:
                Row(null, link.IsPlayingACharacter ? "Asking Lantern about this character…" : "Log in to a character.");
                break;
        }

        ImGui.Spacing();
        DrawTheLastProblem();
    }

    private void DrawTheWayToAddTheCharacter()
    {
        if (DateTime.UtcNow - askedToAdd < AddingTakesAtMost)
        {
            Row(null, "Adding this character…");
            return;
        }

        if (Kit.IconTextButton(FontAwesomeIcon.UserPlus, "Add this character", colour: Palette.Base, fill: Palette.Accent))
        {
            AddTheCharacter();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(Kit.Scaled(240f));
        ImGui.InputTextWithHint("##nickname", "Nickname (optional), e.g. Main", ref characterNickname, NameLength);
        Kit.Tip("Lantern never learns its real name.");
    }

    private void AddTheCharacter()
    {
        askedToAdd = DateTime.UtcNow;
        link.AddThisCharacter(characterNickname);
        characterNickname = string.Empty;
    }

    private void DrawTheChoices()
    {
        ImGui.TextWrapped("Venues you join can only change what's ticked here. Change it later in the Playbill or Settings.");
        ImGui.Spacing();
        ConsentChoices.DrawGrants(consent, sideBySide: true);
        ImGui.Spacing();
        Kit.Heading("Venues open to everyone");
        Kit.MutedWrapped("Your groups' venues ask on each visit. For venues open to everyone:");
        ConsentChoices.DrawPublicVenues(consent);
    }

    private void DrawTheSummary(SetupFacts facts)
    {
        ImGui.TextWrapped(facts.HasTheEssentials
            ? "All set. At a venue, the Playbill asks if you want to join."
            : "Not finished. What's missing:");
        ImGui.Spacing();
        DrawWhatIsSet(facts);
        ImGui.Spacing();
        if (Kit.IconTextButton(FontAwesomeIcon.Eye, "Open the Playbill", "What's changed here, by whom, and how to stop it."))
        {
            openPlaybill();
            IsOpen = false;
        }

        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.PaintBrush, "Open the Studio", "Change how a house or yard looks. Only you see it until you publish at a registered venue."))
        {
            openStudio();
            IsOpen = false;
        }

        ImGui.Spacing();
        ImGui.Separator();
        DrawTheLayout();
        ImGui.Spacing();
        ImGui.Separator();
        DrawHosting();
        ImGui.Spacing();
        Kit.MutedWrapped("\"/phantasm setup\" reopens this. \"/phantasm off\" hides everything. \"/phantasm on\" allows scenes again. Never shown in combat, duties, cutscenes or PvP.");
    }

    // The Studio's own settings, where its layout is chosen.
    public StudioLayoutStore? Layouts { get; init; }

    // Asked here with the other first choices. An answer here is the answer to the Studio's own question.
    private void DrawTheLayout()
    {
        if (Layouts is not { } layouts)
        {
            return;
        }

        Kit.Heading("The Studio's layout");
        Kit.MutedWrapped("Classic keeps the panels in one window. World-first (preview) puts them round the screen edges. Change it later in Settings, Studio.");
        foreach (var shell in Enum.GetValues<Shell>())
        {
            if (ImGui.RadioButton(shell == Shell.World ? $"{ShellNames.Of(shell)} (preview)" : ShellNames.Of(shell), layouts.Layout.Shell == shell))
            {
                layouts.Change(layout => ShellPrompt.Answered(layout, shell));
                layouts.PersistChanges();
            }

            ImGui.SameLine();
        }

        ImGui.NewLine();
    }

    private void DrawWhatIsSet(SetupFacts facts)
    {
        Row(facts.IsLinked, facts.IsLinked ? "This device is linked." : "Not linked. Nothing can be shown or shared.");
        if (!facts.IsLinked)
        {
            if (Kit.IconTextButton(FontAwesomeIcon.Link, "Link this device", "Opens the approval page in your browser."))
            {
                StartLinking();
                step = SetupStep.Link;
            }
        }
        else
        {
            Row(facts.CharacterIsAdded, facts.CharacterIsAdded switch
            {
                true => "This character's added.",
                false => "This character isn't added. Nothing is shown or shared while you play it.",
                null => link.IsPlayingACharacter ? "Asking Lantern about this character…" : "Log in to a character to add it.",
            });
            if (facts.CharacterIsAdded == false)
            {
                DrawTheWayToAddTheCharacter();
            }
        }

        var grants = consent.Book.Grants;
        var withheld = Grants.Kinds.Where(kind => kind != SceneKind.Flashing && !grants.Allows(kind)).Select(ConsentChoices.NameOf).ToArray();
        var flashing = !grants.Flashing ? "Flashing lights off."
            : consent.Book.FlashLimit is { IsOn: true, FlashesPerSecond: var most } ? $"Flashing lights allowed, at most {most} a second."
            : "Flashing lights allowed at any speed.";
        Row(true, $"{(withheld.Length == 0 ? "Every kind of change allowed." : $"Switched off: {string.Join(", ", withheld)}.")} {flashing}");
        Row(true, consent.Book.PublicVenues switch
        {
            Joining.Always => "Venues open to everyone: always join.",
            Joining.Never => "Venues open to everyone: never.",
            _ => "Venues open to everyone: asked on first visit.",
        });
        Row(HasPenumbra(), HasPenumbra() ? "Penumbra installed." : NeedsPenumbra);
        DrawTheLastProblem();
    }

    private const string NeedsPenumbra = "Penumbra is needed for posters, text signs, custom models and pictures. Install it from /xlplugins.";

    // Penumbra is how the game is handed the service's own pictures and models.
    public Func<bool> HasPenumbra { get; set; } = () => true;

    private void DrawPenumbra()
    {
        if (HasPenumbra())
        {
            Row(true, "Penumbra installed.");
        }
        else
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, NeedsPenumbra, Palette.Caution);
        }
    }

    private void DrawHosting()
    {
        Kit.Heading("If you host a venue (optional)");
        vouching.DrawToggle();
        Kit.MutedWrapped(HouseVouching.Explanation);
        if (Kit.IconTextButton(FontAwesomeIcon.ExternalLinkAlt, "Open Groups on the website", "Make a group and invite members, then register the venue from inside the house (Settings, Lantern tab)."))
        {
            link.OpenLightbox(GroupsPage);
        }
    }

    private void DrawTheLastProblem()
    {
        if (link.LastProblem is { } problem)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, problem, Palette.Bad);
            ImGui.Spacing();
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
