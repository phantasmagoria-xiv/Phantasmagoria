using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

internal interface ISettingsPage
{
    string Title { get; }

    void Draw();
}

// Everything that is about the account, the venue and the plugin's health rather than about the scene.
internal sealed class SettingsWindow : ThemedWindow
{
    private readonly IReadOnlyList<ISettingsPage> pages;
    private readonly Action openStudio;
    private readonly SetupWindow setup;
    private string? wanted;

    public Action ShowReleaseNotes { get; set; } = () => { };

    public Action OpenDiscord { get; set; } = () => { };

    public Action ShowMeAround { get; set; } = () => { };

    public SettingsWindow(IPluginLog log, Action openStudio, SetupWindow setup, params ISettingsPage[] pages)
        : base("Phantasmagoria — settings###phantasmagoria-settings", log)
    {
        this.pages = pages;
        this.openStudio = openStudio;
        this.setup = setup;
        Size = new Vector2(560f, 620f);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(420f, 320f) };
    }

    public void Show<TPage>()
        where TPage : ISettingsPage
    {
        Bring();
        wanted = pages.OfType<TPage>().FirstOrDefault()?.Title;
    }

    protected override void DrawContents()
    {
        setup.DrawReminder();
        var footer = ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y * 2f;
        using (var tabs = ImRaii.TabBar("pages"))
        {
            if (tabs)
            {
                foreach (var page in pages)
                {
                    using var tab = ImRaii.TabItem(page.Title, page.Title == wanted ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);
                    if (!tab)
                    {
                        continue;
                    }

                    using var contents = ImRaii.Child($"page-{page.Title}", new Vector2(0f, -footer), false);
                    if (contents)
                    {
                        page.Draw();
                    }
                }
            }
        }

        wanted = null;
        DrawFooter();
    }

    // The way to the other two windows, kept out of the tabs so they are not mistaken for pages.
    private void DrawFooter()
    {
        ImGui.SetCursorPosY(ImGui.GetWindowContentRegionMax().Y - ImGui.GetFrameHeight() - (ImGui.GetStyle().ItemSpacing.Y * 2f));
        ImGui.Separator();
        const string studio = "Open the Studio";
        const string again = "Run setup again";
        const string notes = "Release notes";
        const string discord = "Discord";
        const string tour = "Show me around";
        var width = Kit.IconTextButtonWidth(FontAwesomeIcon.PaintBrush, studio) + Kit.IconTextButtonWidth(FontAwesomeIcon.Redo, again) + ImGui.GetStyle().ItemSpacing.X;
        var links = Kit.IconTextButtonWidth(FontAwesomeIcon.Scroll, notes) + Kit.IconTextButtonWidth(FontAwesomeIcon.Comments, discord) + Kit.IconTextButtonWidth(FontAwesomeIcon.MapSigns, tour) + ImGui.GetStyle().ItemSpacing.X * 2f;
        DrawLinks(ImGui.GetContentRegionAvail().X - width - links > ImGui.GetStyle().ItemSpacing.X * 2f);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - width));
        if (Kit.IconTextButton(FontAwesomeIcon.Redo, again, "Linking, your character and what venues may show. Also: /phantasm setup"))
        {
            setup.IsOpen = true;
        }

        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.PaintBrush, studio, "Change how a house or yard looks. Only you see it until you publish at a registered venue."))
        {
            openStudio();
        }
    }

    // On the left, away from the two windows. In a narrow window they keep only their icons.
    private void DrawLinks(bool withLabels)
    {
        if (Kit.IconTextOrIconButton(withLabels, FontAwesomeIcon.Scroll, "Release notes", "What changed in each version."))
        {
            ShowReleaseNotes();
        }

        ImGui.SameLine();
        if (Kit.IconTextOrIconButton(withLabels, FontAwesomeIcon.Comments, "Discord", "News, known problems and help."))
        {
            OpenDiscord();
        }

        ImGui.SameLine();
        if (Kit.IconTextOrIconButton(withLabels, FontAwesomeIcon.MapSigns, "Show me around", "A short walk through settings: linking this device, the safety switch and the way to the Studio."))
        {
            ShowMeAround();
        }

        ImGui.SameLine();
    }
}
