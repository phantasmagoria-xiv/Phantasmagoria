using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;
using Usher;

namespace Phantasmagoria.Ui;

// The tutorials that came with the plugin, to start, carry on with or run again. Usher draws the list and the tutorials.
internal sealed class TutorialsWindow : ThemedWindow
{
    private readonly TutorialGuide usher;

    public TutorialsWindow(TutorialGuide usher, IPluginLog log)
        : base("Phantasmagoria — tutorials###phantasmagoria-tutorials", log)
    {
        this.usher = usher;
        Size = new Vector2(460f, 440f);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(360f, 240f) };
    }

    protected override void DrawContents()
    {
        Kit.MutedWrapped("Points things out as you go. You do the clicking.");
        ImGui.Spacing();
        usher.DrawList();
    }
}
