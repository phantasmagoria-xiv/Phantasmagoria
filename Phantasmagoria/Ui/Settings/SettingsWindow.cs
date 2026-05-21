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
    private readonly SetupWindow setup;
    private string? wanted;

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
        IsOpen = true;
        wanted = pages.OfType<TPage>().FirstOrDefault()?.Title;
    }

    protected override void DrawContents()
    {
        setup.DrawReminder();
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
        if (ImGui.TabItemButton("Open the Studio", ImGuiTabItemFlags.Trailing))
        {
            openStudio();
        }

        Kit.Tip("The Studio is where a venue's hosts change how a house or yard looks. Anyone can try it in a house. Only you see what you build until the house is registered as a venue and you publish.");
        if (ImGui.TabItemButton("Run setup again", ImGuiTabItemFlags.Trailing))
        {
            setup.IsOpen = true;
        }

        Kit.Tip("Takes you through linking this device, adding your character and choosing what you allow venues to show you. Also: /phantasm setup");
    }
}
