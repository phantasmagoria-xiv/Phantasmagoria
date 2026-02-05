namespace Phantasmagoria.Core.Lantern;

// Lantern's clock as told from here by timed exchanges. Of the recent ones the quickest is believed, since it waited least on the way.
public sealed class ServerClock
{
    private const int ExchangesKept = 8;

    private readonly Lock gate = new();
    private readonly Queue<(long OffsetMs, long RoundTripMs)> recent = new();
    private (long OffsetMs, long RoundTripMs)? believed;

    public int Exchanges { get; private set; }

    public long? OffsetMs => believed?.OffsetMs;

    public long? RoundTripMs => believed?.RoundTripMs;

    public long? ServerTimeMs(long localMs) => believed is { } best ? localMs + best.OffsetMs : null;

    public void Record(long sentMs, long serverReceivedMs, long serverSentMs, long heardMs)
    {
        var roundTripMs = heardMs - sentMs - (serverSentMs - serverReceivedMs);
        if (roundTripMs < 0)
        {
            return;
        }

        var offsetMs = (serverReceivedMs - sentMs + (serverSentMs - heardMs)) / 2;
        lock (gate)
        {
            recent.Enqueue((offsetMs, roundTripMs));
            if (recent.Count > ExchangesKept)
            {
                recent.Dequeue();
            }

            believed = recent.MinBy(exchange => exchange.RoundTripMs);
            Exchanges++;
        }
    }
}
