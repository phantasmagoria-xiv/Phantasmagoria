using Dalamud.Interface;

namespace Phantasmagoria.Ui.Studio;

internal enum PanelHome
{
    Left,
    Right,
    Below,
}

// One panel of the studio. To add one, write a class with these members, add it to the list given to the studio window,
// and name it in the workspaces that should show it. Until it is named it docks in Build where its home says.
// It can float as a window of its own, and is remembered either way.
internal interface IStudioPanel
{
    string Title { get; }

    FontAwesomeIcon Icon { get; }

    PanelHome Home { get; }

    void Draw();
}

// A panel that wants to know when its tab is clicked.
internal interface IHearsItsTab
{
    void TabWasClicked();
}

// A panel that shows other panels inside it, so asking for one of them shows it there.
internal interface IHoldsPanels
{
    bool Holds(IStudioPanel panel);

    void Show(IStudioPanel panel);
}

internal sealed record Placeable(string Name, Action Arm, string? Kind = null);

// A panel whose entries can be put on the pointer by name, for the command box.
internal interface IPlaceableSource
{
    string Noun { get; }

    IEnumerable<Placeable> Placeables { get; }
}
