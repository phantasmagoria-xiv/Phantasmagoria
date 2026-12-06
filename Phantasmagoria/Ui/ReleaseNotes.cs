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
        new("1.0.1",
        [
            Highlight("Zones hold furnishings. Furnishings, lights and effects in a zone only show to whoever's inside it."),
            Highlight("Stages panel. All your stages in one list. /phantasm stages"),
            Entry("Public anchors list right away."),
            Entry("Anchor stages only show inside their outline, and fade in."),
            Entry("Anchor markers fade as you walk up, and can be hidden in Safety."),
            Entry("House claims need a Lodestone-verified character. Contested claims go to an operator."),
            Entry("\"Stage\" instead of \"venue\"."),
        ]),
        new("1.0",
        [
            Important("The first public release."),
            Highlight("Added open-world stages: a group can set down a Projection Anchor outside a house and build on it."),
            Entry("Anchors are circles, squares or rectangles in three sizes, and each size holds as much as its room allows.", 1),
            Entry("You are asked before seeing a public anchor's stage, in the Playbill.", 1),
            Entry("A marker shows where an anchor stands while you are near it. You can hide markers in the Safety settings.", 1),
            Entry("Anchors can also stand on housing streets, clear of the plots.", 1),
            Entry("Personal anchors, private until you make them public.", 1),
            Highlight("Added the workshop panel to the Studio, with search, sorting, tags and previews."),
            Entry("Save what you find to your own shelf or your group's.", 1),
            Highlight("Groups can now be paused, and what each group may show you is your own choice."),
            Entry("Your choices follow you to every device.", 1),
            Highlight("Snapshots now keep everything on a stage, the outliner's folders included, and work on Projection Anchors."),
            Entry("Saved replaces Look in the scene menu: choose a saved stage to open it.", 1),
            Entry("Pictures and models can now be uploaded from the plugin."),
            Entry("Added pairing from chat with /phantasm pair, and a Pairs tab in Settings."),
            Entry("You can now register your own house from the Lantern tab."),
            Entry("Added nine new tutorials."),
            Entry("Setup now starts with joining the Discord."),
            Entry("Fixed large live edits not reaching guests, and edits lost when the connection dropped."),
            Entry("Fixed the library and outliner closing when you placed something."),
        ]),
        new("0.11",
        [
            Important("Removed the fixed limit of three flashes a second."),
            Entry("With flashing turned on, lights now flash as fast as the host set them.", 1),
            Entry("Added Limit flashing to the Safety settings, for anyone who wants a cap. You choose how many flashes a second.", 1),
            Highlight("Added a second Studio layout, World-first, that stands the tools round the game's view."),
            Entry("You are asked once which layout to use.", 1),
            Entry("It keeps clear of the game's HUD.", 1),
            Highlight("Things in the world can now be clicked to select them, with an action wheel under the pointer."),
            Highlight("Reworked effects."),
            Entry("Effects can be turned, sized, tinted, recoloured and timed.", 1),
            Entry("Added the effects the game's own zones place.", 1),
            Entry("Recolouring needs Penumbra.", 1),
            Highlight("Added weather effects from other zones."),
            Entry("Linking from the game is now the only step needed to verify an account."),
            Entry("Added Release notes, Discord and Show me around buttons to the settings window."),
            Entry("Fixed windows opening folded, and drawers overlapping in a narrow Studio."),
        ]),
        new("0.10.1",
        [
            Entry("Shortened text throughout."),
        ]),
        new("0.10",
        [
            Highlight("Added text signs in the game's fonts."),
            Entry("Guests can turn signs off.", 1),
            Highlight("Venues you have visited now load from a cache, a few things each frame."),
            Entry("Added a Storage page in settings.", 1),
            Entry("Reworked the yard editor. A yard is now kept to its own plot."),
            Entry("Added a Zones panel."),
            Entry("The plugin now says when Penumbra is missing."),
            Entry("Lowered the furnishing limit to 512."),
        ]),
        new("0.9",
        [
            Highlight("Added the workshop: venues share pictures, models, prefabs and whole scenes."),
            Entry("Adult workshop content stays behind a confirmation.", 1),
            Highlight("Reworked the browsers into one Library panel, with favourites and recent picks."),
            Entry("Added light presets. Looks are called presets now too."),
            Entry("Models now have their own consent switch."),
            Entry("The next item can now be set up in the inspector before it is placed."),
        ]),
        new("0.8",
        [
            Important("Pictures and models need Penumbra."),
            Highlight("Added group pictures."),
            Entry("Hang them as posters, put them on housing items or project them through lights.", 1),
            Entry("Moving pictures work too.", 1),
            Entry("Pictures have their own consent switch.", 1),
            Highlight("Added models uploaded by a group."),
            Highlight("Added scenery from the game's zones."),
            Entry("Furnishings and scenery can now be made solid. Guests can refuse being blocked."),
            Entry("Service announcements are now shown in chat, the Playbill and the Studio."),
        ]),
        new("0.7",
        [
            Highlight("Added zones: one part of a house can have its own look."),
            Highlight("Added game macros that fire cues, with their own icons."),
            Entry("Added furnishing states and scene snapshots."),
            Entry("Added limits on how much a venue may show you, on the new Showing page in settings."),
            Entry("Reworked the setup window and the Keys page."),
            Entry("Fixed a number of problems in the outliner, the timeline and the look browser."),
        ]),
        new("0.6",
        [
            Highlight("Reworked the whole interface into the Studio."),
            Entry("Added an outliner, an inspector, browsers, a timeline and workspaces. The old window is gone.", 1),
            Entry("Added a command box and more shortcuts.", 1),
            Highlight("Added cues, a cue pad and tempo tools for running a show."),
            Highlight("Added public venues, and the Playbill to find them."),
            Entry("Venues can be reported from the Playbill.", 1),
            Entry("Added a setup window for first use, and a settings window."),
            Important("Flashing lights are now off until you turn them on, and are held to three flashes a second for everyone."),
        ]),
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
