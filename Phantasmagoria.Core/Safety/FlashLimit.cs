namespace Phantasmagoria.Core.Safety;

// The most flashes a second a player chose to be shown, or none. It is theirs alone: it shapes their own view and is
// never sent to a host or to Lantern.
public readonly record struct FlashLimit
{
    public const int Fewest = 1;
    public const int Most = 10;
    public const int Usual = 3;

    public static readonly FlashLimit None;

    private FlashLimit(int flashesPerSecond) => FlashesPerSecond = flashesPerSecond;

    public int FlashesPerSecond { get; }

    public bool IsOn => FlashesPerSecond > 0;

    // A flash is two opposing large changes.
    public int MostLargeChangesPerSecond => 2 * FlashesPerSecond;

    public static FlashLimit Of(int flashesPerSecond) => new(Math.Clamp(flashesPerSecond, Fewest, Most));
}
