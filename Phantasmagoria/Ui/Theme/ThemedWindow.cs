using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;

namespace Phantasmagoria.Ui.Theme;

// Every window of ours: it wears the theme, opens unfolded, and a fault while drawing is logged once and shown instead of
// thrown at Dalamud.
internal abstract class ThemedWindow(string name, IPluginLog log, ImGuiWindowFlags flags = ImGuiWindowFlags.None) : Window(name, flags)
{
    private readonly StudioTheme theme = new();
    private string? fault;

    private string Timed => field ??= $"Window: {WindowName.Split("###")[0].Replace("Phantasmagoria — ", string.Empty)}";

    // A window asked for is shown whole, even if it was folded to its title bar when last seen.
    public override void OnOpen()
    {
        Collapsed = false;
        CollapsedCondition = ImGuiCond.Always;
    }

    // Asked for while already open, it unfolds and comes forward too.
    public void Bring()
    {
        if (IsOpen)
        {
            Collapsed = false;
            CollapsedCondition = ImGuiCond.Always;
            BringToFront();
        }

        IsOpen = true;
    }

    public sealed override void PreDraw() => theme.PutOn();

    public sealed override void PostDraw()
    {
        theme.TakeOff();
        Collapsed = null;
    }

    public sealed override void Draw()
    {
        try
        {
            using var timed = Diagnostics.FrameClock.Measure(Timed);
            DrawContents();
            fault = null;
        }
        catch (Exception failure)
        {
            if (fault != failure.Message)
            {
                log.Error(failure, "Could not draw {Window}", WindowName);
            }

            fault = failure.Message;
        }

        if (fault is not null)
        {
            ImGui.TextColored(Palette.Bad, "Couldn't draw this window. Details in /xllog.");
        }
    }

    protected abstract void DrawContents();
}
