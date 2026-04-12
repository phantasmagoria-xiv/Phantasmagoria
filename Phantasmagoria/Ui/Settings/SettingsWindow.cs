using System.Numerics;
using Dalamud.Bindings.ImGui;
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
    private readonly Action openSetup;
    private string? wanted;

    public SettingsWindow(IPluginLog log, Action openStudio, Action openSetup, params ISettingsPage[] pages)
        : base("Phantasmagoria — settings and Lantern###phantasmagoria-settings", log)
    {
        this.pages = pages;
        this.openStudio = openStudio;
        this.openSetup = openSetup;
        Size = new Vector2(560f, 620f);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(420f, 320f) };
    }

    public void Show<TPage>()
        where TPage : ISettingsPage
    {
        IsOpen = true;
        wanted = pages.OfType<TPage>().FirstOrDefault()?.Title;
    }

    protected override void DrawContents()
    {
        using var tabs = ImRaii.TabBar("pages");
        if (!tabs)
        {
            return;
        }

        foreach (var page in pages)
        {
            using var tab = ImRaii.TabItem(page.Title, page.Title == wanted ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);
            if (!tab)
            {
                continue;
            }

            using var contents = ImRaii.Child($"page-{page.Title}", Vector2.Zero, false);
            if (contents)
            {
                page.Draw();
            }
        }

        wanted = null;
        if (ImGui.TabItemButton("Open the studio", ImGuiTabItemFlags.Trailing))
        {
            openStudio();
        }

        Kit.Tip("The studio is where a venue's hosts dress a house or yard. Anyone can try it in a house: what you build is seen by you alone until a venue is registered and published.");
        if (ImGui.TabItemButton("Run setup again", ImGuiTabItemFlags.Trailing))
        {
            openSetup();
        }

        Kit.Tip("Walks through linking, your character, what you are willing to see and hosting. Also: /phantasm setup");
    }
}
