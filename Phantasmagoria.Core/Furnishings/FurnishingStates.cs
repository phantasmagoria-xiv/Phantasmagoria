using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;

namespace Phantasmagoria.Core.Furnishings;

// One of the looks a furnishing can be switched to: the place it has in the furnishing's own list, counted from 0,
// and the animation of the model that brings it about.
public readonly record struct FurnishingState(int Index, int Timeline, string TimelineName, bool PlaysByItself);

// The states a furnishing's model says it has. Most furnishings have none.
public sealed record FurnishingStates(ImmutableArray<FurnishingState> All)
{
    public static readonly FurnishingStates None = new([]);

    private static readonly Dictionary<string, string> PlainNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["on"] = "On",
        ["off"] = "Off",
        ["of"] = "Off",
        ["open"] = "Open",
        ["close"] = "Closed",
    };

    // A furnishing whose states all lead to one animation has nothing to switch between.
    public bool CanBeSwitched => All.Select(state => state.Timeline).Distinct().Skip(1).Any();

    // The state the model starts in by itself, where it says so.
    public int? Resting => All.Where(state => state.PlaysByItself).Select(state => (int?)state.Index).FirstOrDefault();

    public bool Has(int index) => All.Any(state => state.Index == index);

    // The state a new keyframe takes after this one, so that it changes something.
    public int After(int? index)
    {
        if (All.IsEmpty)
        {
            return 0;
        }

        var later = All.Where(state => state.Index > index).Select(state => (int?)state.Index).FirstOrDefault();
        return later ?? All[0].Index;
    }

    // On, Off, Open and Closed where the model's own names say so and tell the states apart;
    // otherwise the state's number, with the model's name for it.
    public string NameOf(int index)
    {
        if (All.FirstOrDefault(state => state.Index == index) is not { TimelineName: not null } state)
        {
            return $"State {index + 1}";
        }

        var plain = All.Select(each => PlainNames.GetValueOrDefault(each.TimelineName)).ToArray();
        var namesTellThemApart = plain.All(name => name is not null) && plain.Distinct().Count() == plain.Length;
        return namesTellThemApart ? PlainNames[state.TimelineName]
            : state.TimelineName.Length > 0 ? $"State {index + 1} ({state.TimelineName})"
            : $"State {index + 1}";
    }

    public bool Equals(FurnishingStates? other) => other is not null && All.SequenceEqual(other.All);

    public override int GetHashCode() => All.Length;
}

// Reads a furnishing's states out of its shared group file. The scene inside names its animations, and holds a list
// of sixteen places, each empty or naming the animation that state plays. The game copies that list onto the
// furnishing when it loads, and plays from it when the furnishing is switched.
public static class SharedGroupFile
{
    private const int Scene = 0x14;
    private const int OffsetOfTimelines = 0x10;
    private const int OffsetOfStates = 0x20;
    private const int StatesStartAt = 5;
    private const int TimelineSize = 0x2C;
    private const int TimelineNameOffset = 0x04;
    private const int TimelinePlaysByItself = 0x20;
    private const int LongestName = 64;

    public const int Places = 16;

    public static FurnishingStates StatesIn(ReadOnlySpan<byte> file)
    {
        if (file.Length < Scene + OffsetOfStates + sizeof(int) || !file[..4].SequenceEqual("SGB1"u8) || !file.Slice(12, 4).SequenceEqual("SCN1"u8))
        {
            return FurnishingStates.None;
        }

        var timelines = Scene + Int(file, Scene + OffsetOfTimelines);
        var states = Scene + Int(file, Scene + OffsetOfStates);
        if (timelines <= Scene || states <= Scene || !Holds(file, timelines, 2 * sizeof(int)) || !Holds(file, states + StatesStartAt, Places))
        {
            return FurnishingStates.None;
        }

        var first = timelines + Int(file, timelines);
        var count = Int(file, timelines + sizeof(int));
        if (count <= 0 || count > byte.MaxValue || !Holds(file, first, count * TimelineSize))
        {
            return FurnishingStates.None;
        }

        var found = ImmutableArray.CreateBuilder<FurnishingState>();
        for (var place = 0; place < Places; place++)
        {
            var wanted = file[states + StatesStartAt + place];
            for (var index = 0; wanted != 0 && index < count; index++)
            {
                var timeline = first + index * TimelineSize;
                if (BinaryPrimitives.ReadUInt32LittleEndian(file[timeline..]) == wanted)
                {
                    found.Add(new FurnishingState(place, wanted, NameAt(file, timeline + Int(file, timeline + TimelineNameOffset)), file[timeline + TimelinePlaysByItself] != 0));
                    break;
                }
            }
        }

        return found.Count == 0 ? FurnishingStates.None : new FurnishingStates(found.ToImmutable());
    }

    private static int Int(ReadOnlySpan<byte> file, int at) => BinaryPrimitives.ReadInt32LittleEndian(file[at..]);

    private static bool Holds(ReadOnlySpan<byte> file, int at, int length) => at >= 0 && length >= 0 && at <= file.Length - length;

    private static string NameAt(ReadOnlySpan<byte> file, int at)
    {
        if (at <= 0 || at >= file.Length)
        {
            return string.Empty;
        }

        var name = file[at..Math.Min(file.Length, at + LongestName)];
        var end = name.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? name : name[..end]);
    }
}
