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
}
