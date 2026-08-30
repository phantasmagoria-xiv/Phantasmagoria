using Phantasmagoria.Storage;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Interop.Atmosphere;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Panels;
using Phantasmagoria.Ui.Panels.Beat;
using Phantasmagoria.Ui.Panels.Timeline;

namespace Phantasmagoria.Ui.Studio;

// The panels a show is run from: the pads that fire its cues, the timeline that writes them, and the beat they keep.
internal static class ShowPanels
{
    public static IStudioPanel[] For(
        Workbench bench,
        CueDeck deck,
        ClubKit club,
        ShowMaster master,
        EnvironmentDirector director,
        SkyCatalogue skies,
        WeatherCatalogue weathers,
        FurnishingCatalogue furnishings,
        StudioLayoutStore layouts,
        MacroMaker macroMaker,
        Action openKeySettings,
        Action<IStudioPanel> bringForward)
    {
        var focus = new CueFocus();
        var words = new CueWords(bench, weathers, furnishings);
        var timeline = new TimelinePanel(bench, deck, club, focus, words, new KeyframeEditor(bench, deck, words, skies, weathers), new TrackMenu(bench, deck, words), director);
        return
        [
            new CuePadPanel(deck, master, focus, layouts, macroMaker, openKeySettings, () => bringForward(timeline)),
            timeline,
            new BeatPanel(bench, club, new AnimatorEditor(bench, club), new MotionEditor(bench, club)),
        ];
    }
}
