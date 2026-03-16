using Dalamud.Interface;

namespace Phantasmagoria.Ui.Studio;

internal enum PanelHome
{
    Left,
    Right,
    Below,
}

// One panel of the studio. To add one, write a class with these members and add it to the list given to the studio window;
// it then docks in its home, can float as a window of its own, and is remembered either way.
internal interface IStudioPanel
{
    string Title { get; }

    FontAwesomeIcon Icon { get; }

    PanelHome Home { get; }

    void Draw();
}
