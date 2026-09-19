using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;

namespace Phantasmagoria.Interop.Atmosphere;

internal sealed record StatePoke(int Offset, byte[] Bytes);

internal sealed record CopyRoute(string Destination, string Source, long Calls);

internal sealed unsafe class EnvironmentProbe
{
    private static readonly int StateSize = sizeof(EnvState);

    private readonly Lock gate = new();
    private readonly Dictionary<(nint Destination, nint Source), long> routes = [];
    private readonly byte[] real = new byte[StateSize];
    private readonly byte[] directed = new byte[StateSize];
    private List<StatePoke> pokes = [];
    private long blends;

    public byte[] Real
    {
        get { lock (gate) return (byte[])real.Clone(); }
    }

    public byte[] Directed
    {
        get { lock (gate) return (byte[])directed.Clone(); }
    }

    public IReadOnlyList<StatePoke> Pokes
    {
        get { lock (gate) return pokes; }
        set { lock (gate) pokes = [.. value]; }
    }

    // Frames on which the game blended into the rendered state rather than copied it; counted in debug builds only.
    public long Blends => Interlocked.Read(ref blends);

    public IReadOnlyList<CopyRoute> Routes
    {
        get
        {
            lock (gate)
            {
                var manager = (nint)EnvManager.Instance();
                return [.. routes.Select(route => new CopyRoute(
                    Describe(route.Key.Destination, manager),
                    Describe(route.Key.Source, manager),
                    route.Value))];
            }
        }
    }

    public void CountRoute(EnvState* destination, EnvState* source)
    {
        lock (gate)
        {
            var route = ((nint)destination, (nint)source);
            routes[route] = routes.GetValueOrDefault(route) + 1;
        }
    }

    public void CountBlend() => Interlocked.Increment(ref blends);

    public void ObserveReal(EnvState* destination)
    {
        lock (gate)
        {
            new ReadOnlySpan<byte>(destination, StateSize).CopyTo(real);
        }
    }

    public void PokeAndObserveDirected(EnvState* destination)
    {
        lock (gate)
        {
            var state = new Span<byte>(destination, StateSize);
            foreach (var poke in pokes)
            {
                if (poke.Offset >= 0 && poke.Offset + poke.Bytes.Length <= StateSize)
                {
                    poke.Bytes.CopyTo(state[poke.Offset..]);
                }
            }

            state.CopyTo(directed);
        }
    }

    private static string Describe(nint address, nint manager)
    {
        var offset = address - manager;
        return manager != 0 && offset is >= 0 and < 0x2000
            ? $"EnvManager+0x{offset:X}"
            : $"0x{address:X}";
    }
}
