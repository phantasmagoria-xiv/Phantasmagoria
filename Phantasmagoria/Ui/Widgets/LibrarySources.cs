using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace Phantasmagoria.Ui.Widgets;

// Where Pictures and Models take what they offer: what the group uploaded itself, the group's shelf of workshop items, or
// the player's own shelf, which goes with them to any stage.
internal enum LibrarySource
{
    TheGroups,
    GroupShelf,
    MyShelf,
}

internal sealed class LibrarySources(string id, string plural)
{
    private LibrarySource chosen = LibrarySource.TheGroups;
    private LibrarySource? wanted;

    public LibrarySource Chosen => chosen;

    // Brought to the front on the next frame, such as after something was placed from the workshop.
    public void Show(LibrarySource source) => wanted = source;

    public void Draw()
    {
        using var bar = ImRaii.TabBar(id);
        if (!bar)
        {
            return;
        }

        foreach (var source in Enum.GetValues<LibrarySource>())
        {
            using var tab = ImRaii.TabItem(TitleOf(source), source == wanted ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);
            Kit.Tip(TipOf(source));
            if (tab)
            {
                chosen = source;
            }
        }

        wanted = null;
    }

    // Why the chosen source has nothing to offer here, or null when it may.
    public bool DrawWhyNothing(Guid? troupe, int count)
    {
        if (chosen != LibrarySource.MyShelf && troupe is null)
        {
            Kit.EmptyState(FontAwesomeIcon.MapMarkerAlt, "Stand on one of your group's stages", $"The group's {plural} show here on its stages. My shelf works anywhere.");
            return true;
        }

        if (count > 0 || chosen == LibrarySource.TheGroups)
        {
            return false;
        }

        Kit.EmptyState(
            FontAwesomeIcon.Store,
            chosen == LibrarySource.MyShelf ? "Your shelf is empty" : "The group's shelf is empty",
            chosen == LibrarySource.MyShelf
                ? $"Save {plural} to it from the Workshop panel."
                : $"Editors save {plural} to it from the Workshop panel or the website.");
        return true;
    }

    private static string TitleOf(LibrarySource source) => source switch
    {
        LibrarySource.GroupShelf => "Group's shelf",
        LibrarySource.MyShelf => "My shelf",
        _ => "Group's own",
    };

    private string TipOf(LibrarySource source) => source switch
    {
        LibrarySource.GroupShelf => $"Workshop {plural} saved by the group.",
        LibrarySource.MyShelf => $"Workshop {plural} you saved, on any stage.",
        _ => $"{plural[..1].ToUpperInvariant()}{plural[1..]} the group uploaded.",
    };
}
