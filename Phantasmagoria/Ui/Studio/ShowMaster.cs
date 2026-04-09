using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;

namespace Phantasmagoria.Ui.Studio;

// The controls that bring the whole stage back, wherever they are shown: stop everything, fade back to how the
// stage is dressed, and the blackout.
internal sealed class ShowMaster(Workbench bench, CueDeck deck)
{
    private float fadeSeconds = CueDeck.UsualResetMs / 1000f;

    public const float LongestFadeSeconds = CueLimits.LongestReleaseMs / 1000f;

    public float FadeSeconds
    {
        get => fadeSeconds;
        set => fadeSeconds = Math.Clamp(value, 0f, LongestFadeSeconds);
    }

    public int FadeMs => (int)MathF.Round(fadeSeconds * 1000f);

    public string? WhyNotRelease =>
        (deck.CanFire || deck.IsRehearsing ? null : deck.WhyNotFire)
        ?? (deck.Playing.Count == 0 && !deck.IsRehearsing ? "Nothing is being performed." : null);

    public string? WhyNoBlackout => deck.WhyNotFire ?? (TheBlackout is null ? deck.WhyNotEdit : null);

    public bool IsDark
    {
        get
        {
            if (TheBlackout is not { } blackout)
            {
                return false;
            }

            var playing = deck.Playing;
            for (var index = playing.Count - 1; index >= 0; index--)
            {
                if (playing[index].CueId == blackout.Id)
                {
                    return playing[index].State != PlayState.Releasing;
                }
            }

            return false;
        }
    }

    private Cue? TheBlackout => Blackout.In(deck.Cues);

    public static string BlackoutTip(bool isDark) => isDark
        ? "Let the blackout go: the house lights return over the fade beside Reset to base."
        : "Take every light on the stage down to nothing and hold it there. The first press adds a Blackout cue to this stage, which you can retime in the timeline.";

    public void StopAll() => deck.StopAll();

    public void ResetToBase() => deck.ResetToBase(FadeMs);

    // The first blackout on a stage adds its Blackout cue, which hosts may then retime in the timeline.
    public void BlackoutOrLightsUp()
    {
        var blackout = TheBlackout;
        if (IsDark)
        {
            deck.Stop(blackout!.Id, FadeMs);
        }
        else if (blackout is not null)
        {
            deck.Fire(blackout.Id);
        }
        else
        {
            var made = Blackout.New(Guid.NewGuid());
            if (deck.Put(made))
            {
                deck.Fire(made.Id);
            }
            else
            {
                bench.Say($"No blackout cue was added: a stage holds at most {CueLimits.Cues} cues.", isBad: true);
            }
        }
    }
}
