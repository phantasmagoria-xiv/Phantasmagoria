using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells;

// The switcher between the Studio's two layouts, and all the rest of the plugin knows of either. It owns whether the
// Studio is open, follows the layout the workspace in view asks for, and changes over between frames.
internal sealed class StudioShells
{
    private readonly Workbench bench;
    private readonly PanelHost host;
    private readonly StudioWindow window;
    private readonly ClassicShell classic;
    private readonly WorldShell world;
    private readonly IPluginLog log;
    private readonly ShellSwitch swap;
    private bool openInTheWorld;

    public StudioShells(Workbench bench, PanelHost host, StudioWindow window, WorldShell world, IPluginLog log)
    {
        this.bench = bench;
        this.host = host;
        this.window = window;
        this.world = world;
        this.log = log;
        classic = new ClassicShell(window, host);
        swap = new ShellSwitch(bench.Layouts.Layout.ShellInView);
        host.IsStudioOpen = () => IsOpen;
        bench.ShowPanel = panel => Current.Show(panel);
    }

    public Shell InForce => swap.InForce;

    public bool WorldIsFaulted => swap.WorldIsFaulted;

    // In the classic layout the window's own button and Esc close the Studio, so the window speaks for it.
    public bool IsOpen
    {
        get => InForce == Shell.Classic ? window.IsOpen : openInTheWorld;
        set
        {
            if (InForce == Shell.Classic)
            {
                window.IsOpen = value;
            }
            else
            {
                openInTheWorld = value;
            }
        }
    }

    public bool HasFocus => IsOpen && Current.HasFocus;

    public bool IsEngaged => IsOpen && Current.IsEngaged;

    public Vector2? Centre => Current.Centre;

    public bool WasDrawnThisFrame => IsOpen && Current.WasDrawnThisFrame;

    public bool ADrawerWouldClose => InForce == Shell.World && world.ADrawerWouldClose;

    private IStudioShell Current => InForce == Shell.World ? world : classic;

    public void Toggle() => IsOpen = !IsOpen;

    public void LetGoOfDrawers() => world.LetGoOfDrawers();

    // Once a frame, before anything asks. A window asked open by name while World-first is in force opens the Studio as it is.
    public void Follow()
    {
        var open = IsOpen || window.IsOpen;
        var somethingIsInTheHand = ImGui.GetIO().WantTextInput || Kit.APopupIsOpen || ImGui.IsAnyMouseDown();
        if (swap.Follow(bench.Layouts.Layout.ShellInView, somethingIsInTheHand))
        {
            HandOver();
        }

        (window.IsOpen, openInTheWorld) = InForce == Shell.Classic ? (open, false) : (false, open);
    }

    // What was in front stays in front: a tab becomes its side's drawer, and a drawer its column's tab.
    private void HandOver()
    {
        if (InForce == Shell.World)
        {
            world.Take(window.Handover);
            return;
        }

        foreach (var side in Rails.Sides)
        {
            host.WantInFront(world.Handover.InFrontOn(side));
        }
    }

    // A fault in World-first is not a fault in the Studio: it is logged once and the classic window takes over.
    public void Draw()
    {
        if (InForce != Shell.World || !IsOpen)
        {
            return;
        }

        try
        {
            world.Draw();
        }
        catch (Exception failure)
        {
            log.Error(failure, "Could not draw the World-first layout");
            swap.GiveUpOnWorld();
            bench.LeaveFocus();
            bench.Say("World-first failed. Back to the classic window until reload. See /xllog.", isBad: true);
        }
    }
}
