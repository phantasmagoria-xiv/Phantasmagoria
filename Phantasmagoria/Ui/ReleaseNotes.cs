namespace Phantasmagoria.Ui;

internal enum NoteKind
{
    Entry,
    Highlight,
    Important,
}

internal sealed record Note(string Text, NoteKind Kind = NoteKind.Entry, int Level = 0);

internal sealed record Release(string Version, Note[] Notes);

internal static class ReleaseNotes
{
    // Newest first, and only what someone using the plugin would notice.
    public static readonly Release[] All =
    [
        new("0.5",
        [
            Highlight("Added groups, multi-select and arrays to the scene list."),
            Highlight("Added prefabs and share codes."),
            Entry("A share code can be saved to a file.", 1),
            Entry("Lights and furnishings now fade in and out instead of popping."),
            Entry("A venue's objects now stay hidden until you join it."),
            Entry("A yard is now only shown when you are near it."),
            Entry("Added a plugin icon."),
        ]),
        new("0.4",
        [
            Highlight("You are now asked before joining a venue."),
            Entry("You choose which kinds of things a venue may show you: lights, furnishings, effects and so on.", 1),
            Entry("You are asked again each time you arrive at a venue's plot.", 1),
            Entry("Characters are now added to your account one by one, and shown by a nickname instead of their name."),
        ]),
        new("0.3",
        [
            Highlight("Added Lantern accounts."),
            Entry("Link this device by signing in with Discord in your browser. You never type a password into the game.", 1),
            Highlight("Hosts can now publish a house's scene, and group members get it when they arrive."),
            Highlight("Edits now reach everyone on the stage as they are made."),
            Entry("Fixed unlinking and revoking a device not taking effect straight away."),
        ]),
        new("0.2",
        [
            Highlight("Added click to place: pick a furnishing, light or effect and click where it goes."),
            Highlight("Added a gizmo to move, turn and size whatever is selected."),
            Entry("Added a scene list with undo, duplicate and delete."),
            Entry("Lights can now be aimed, and each light keeps its own animation."),
            Entry("What you build is now saved for each house."),
            Entry("Added these release notes. They open once after an update."),
        ]),
    ];

    public static string Latest => All[0].Version;

    private static Note Entry(string text, int level = 0) => new(text, NoteKind.Entry, level);

    private static Note Highlight(string text, int level = 0) => new(text, NoteKind.Highlight, level);

    private static Note Important(string text, int level = 0) => new(text, NoteKind.Important, level);
}
