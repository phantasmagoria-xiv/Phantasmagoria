using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Onboarding;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui;

// The first-run walk through linking this device, adding the character and the standing choices. A step moves on by itself once it is done.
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

    private SetupFacts Facts => new(link.State == LinkState.Linked, link.CharacterIsAdded);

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
            if (shown != SetupStep.Link)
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
                ImGui.TextWrapped("Choose where the service keeps what it downloads. The folder it uses now is fine for most people, so you can press Next. You can change it any time in Settings, on the Storage tab.");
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
            ? "Closes setup. You can open it again with \"/phantasm setup\" or from Settings."
            : "Closes setup for now. A reminder with a \"Finish setup\" button stays at the top of the Playbill and of Settings.";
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

        if (Kit.Button("Back", whyNot: step == SetupStep.Link ? "This is the first step." : null))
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
        ImGui.TextWrapped("Phantasmagoria lets a venue's hosts change how their house and yard look, for guests who choose to see it. You won't see anything unless you join a venue, and \"/phantasm off\" hides everything Phantasmagoria shows you, at once, anywhere.");
        ImGui.Spacing();
        ImGui.TextWrapped("First, link this device to your account on Lantern, the server Phantasmagoria talks to. The button opens the Phantasmagoria website in your browser. Sign in there with Discord and approve the code this window shows. You'll never type a password into the game.");
        Kit.MutedWrapped("The first time, the website also asks you to prove on the Lodestone that one character is yours.");
        ImGui.Spacing();
        DrawPenumbra();
        ImGui.Spacing();
        var hasFailed = hasTriedLinking && link.LastProblem is not null;
        DrawTheLastProblem();
        if (Kit.IconTextButton(FontAwesomeIcon.Link, hasFailed ? "Try linking again" : "Link this device", "Opens the approval page in your browser and shows the code to approve there.", colour: Palette.Base, fill: Palette.Accent))
        {
            StartLinking();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(Kit.Scaled(240f));
        ImGui.InputTextWithHint("##device-name", "Name for this device (optional)", ref deviceName, NameLength);
        Kit.Tip("How the Phantasmagoria website lists this device, so you can tell your computers apart. For example: Home.");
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
            ImGui.TextWrapped("The approval page has opened in your browser. Sign in there and approve this code:");
            ImGui.Spacing();
            ImGui.SetWindowFontScale(1.8f);
            ImGui.TextColored(Palette.Accent, code);
            ImGui.SetWindowFontScale(1f);
            ImGui.Spacing();
            Row(null, "Waiting for you to approve it in the browser… This step moves on by itself a few seconds after you do.");
            Kit.MutedWrapped("If your browser didn't open, press \"Open the approval page\", or open Devices on the Phantasmagoria website and type the code there.");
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

        if (Kit.Button("Cancel", "Stops waiting and throws the code away. You can link again straight away."))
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
                ImGui.TextWrapped("Phantasmagoria only works for characters you've added to your account. Until you add this one, nothing is shown or shared, and nothing goes to Lantern while you play it.");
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
        Kit.Tip("How the Phantasmagoria website lists this character. Lantern never learns its real name.");
    }

    private void AddTheCharacter()
    {
        askedToAdd = DateTime.UtcNow;
        link.AddThisCharacter(characterNickname);
        characterNickname = string.Empty;
    }

    private void DrawTheChoices()
    {
        ImGui.TextWrapped("A venue you join can only change the kinds of things ticked here. The usual choices are already ticked, so if they suit you, press Next. You can change them any time in the Playbill or in Settings.");
        ImGui.Spacing();
        ConsentChoices.DrawGrants(consent, sideBySide: true);
        ImGui.Spacing();
        Kit.Heading("Venues open to everyone");
        Kit.MutedWrapped("A venue run by a group you're in asks you on each visit, unless you tell it otherwise there. For venues open to everyone:");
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
        if (Kit.IconTextButton(FontAwesomeIcon.Eye, "Open the Playbill", "Shows whether anything's being changed where you are, who's changing it, and how to stop it."))
        {
            openPlaybill();
            IsOpen = false;
        }

        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.PaintBrush, "Open the Studio", "Where a venue's hosts change how their house and yard look. Anyone can try it in a house. Only you see what you build until the house is registered as a venue and you publish."))
        {
            openStudio();
            IsOpen = false;
        }

        ImGui.Spacing();
        ImGui.Separator();
        DrawHosting();
        ImGui.Spacing();
        Kit.MutedWrapped("\"/phantasm setup\" opens this again. \"/phantasm off\" hides everything Phantasmagoria shows you at once, and \"/phantasm on\" allows scenes again. Nothing is ever shown in combat, duties, cutscenes or PvP.");
    }

    private void DrawWhatIsSet(SetupFacts facts)
    {
        Row(facts.IsLinked, facts.IsLinked ? "This device is linked." : "This device isn't linked, so nothing can be shown to you or shared by you.");
        if (!facts.IsLinked)
        {
            if (Kit.IconTextButton(FontAwesomeIcon.Link, "Link this device", "Opens the approval page in your browser and shows the code to approve there."))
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
                false => "This character isn't added, so nothing is shown or shared while you play it.",
                null => link.IsPlayingACharacter ? "Asking Lantern about this character…" : "Log in to a character to add it.",
            });
            if (facts.CharacterIsAdded == false)
            {
                DrawTheWayToAddTheCharacter();
            }
        }

        var grants = consent.Book.Grants;
        var withheld = Grants.Kinds.Where(kind => kind != SceneKind.Flashing && !grants.Allows(kind)).Select(ConsentChoices.NameOf).ToArray();
        var flashing = grants.Flashing ? $"Flashing lights are allowed, at most {FlashLimiter.MostFlashesPerSecond} a second." : "Flashing lights are off: strobes stay steady for you.";
        Row(true, $"{(withheld.Length == 0 ? "You allow every kind of change at venues you join." : $"You've switched off: {string.Join(", ", withheld)}.")} {flashing}");
        Row(true, consent.Book.PublicVenues switch
        {
            Joining.Always => "Venues open to everyone: always join.",
            Joining.Never => "Venues open to everyone: never.",
            _ => "Venues open to everyone: asked on first visit.",
        });
        Row(HasPenumbra(), HasPenumbra() ? "Penumbra installed." : NeedsPenumbra);
        DrawTheLastProblem();
    }

    private const string NeedsPenumbra = "Phantasmagoria needs the Penumbra plugin for everything to work: without it you won't see posters, text signs, a group's own models or pictures on furnishings. Install it from /xlplugins.";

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
        if (Kit.IconTextButton(FontAwesomeIcon.ExternalLinkAlt, "Open Groups on the Phantasmagoria website", "Where you make a group and invite its members. After that, register the venue from inside the house, in Settings on the Lantern tab. The houses you've sent to Lantern are listed there too."))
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
