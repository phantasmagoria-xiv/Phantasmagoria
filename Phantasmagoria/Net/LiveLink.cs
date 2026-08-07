using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Threading.Channels;
using Dalamud.Plugin.Services;
using Google.Protobuf;
using Phantasmagoria.Core.Lantern;
using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Net;

// The open line to Lantern while the player stands on a shared stage. It exists only then, and watches one stage.
internal sealed class LiveLink : IDisposable
{
    private const int LargestFrame = 1024 * 1024;
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestRetry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan BetweenFirstTimeChecks = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan BetweenTimeChecks = TimeSpan.FromSeconds(60);
    private const int FirstTimeChecks = 4;

    private readonly LanternLink link;
    private readonly IPluginLog log;
    private readonly CancellationTokenSource disposal = new();
    private readonly ConcurrentQueue<Wire.Envelope> heard = new();
    private readonly Lock gate = new();
    private (Guid VenueId, string Stage)? attending;
    private CancellationTokenSource? line;
    private Channel<byte[]>? outgoing;
    private Wire.SceneKinds granted = new();

    public LiveLink(LanternLink link, IPluginLog log)
    {
        this.link = link;
        this.log = log;
    }

    public bool IsConnected { get; private set; }

    // The digest of the attended stage's snapshot kept from before, named on attending so an unchanged stage isn't sent again.
    public Func<string> Have { get; set; } = () => string.Empty;

    public ServerClock Clock { get; } = new();

    public long? ServerTimeMs => Clock.ServerTimeMs(LocalMs());

    public void Attend(Guid venueId, string stage, Wire.SceneKinds accepting)
    {
        lock (gate)
        {
            if (attending == (venueId, stage))
            {
                return;
            }

            HangUp();
            granted = accepting;
            attending = (venueId, stage);
            line = CancellationTokenSource.CreateLinkedTokenSource(disposal.Token);
            var cancellation = line.Token;
            Task.Run(() => StayOnTheLineAsync(venueId, stage, cancellation), cancellation);
        }
    }

    public void Leave()
    {
        lock (gate)
        {
            HangUp();
        }
    }

    public void Grant(Wire.SceneKinds accepting)
    {
        granted = accepting;
        Send(new Wire.Envelope { Grant = accepting });
    }

    public void Send(Wire.Envelope envelope) => outgoing?.Writer.TryWrite(envelope.ToByteArray());

    public bool TryHear(out Wire.Envelope envelope) => heard.TryDequeue(out envelope!);

    public void Dispose()
    {
        disposal.Cancel();
        Leave();
    }

    private void HangUp()
    {
        line?.Cancel();
        (line, attending, outgoing, IsConnected) = (null, null, null, false);
        heard.Clear();
    }

    private async Task StayOnTheLineAsync(Guid venueId, string stage, CancellationToken cancellation)
    {
        var retry = FirstRetry;
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                await TalkAsync(venueId, stage, () => retry = FirstRetry, cancellation);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                return;
            }
            catch (Exception failure) when (failure is OperationCanceledException or WebSocketException or HttpRequestException or LanternException or NotLinkedException or CharacterNotAddedException or InvalidProtocolBufferException)
            {
                log.Debug("The live line to Lantern dropped: {Reason}", failure.Message);
            }
            finally
            {
                if (!cancellation.IsCancellationRequested)
                {
                    (IsConnected, outgoing) = (false, null);
                }
            }

            try
            {
                await Task.Delay(retry, cancellation);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            retry = retry * 2 < LongestRetry ? retry * 2 : LongestRetry;
        }
    }

    private async Task TalkAsync(Guid venueId, string stage, Action connected, CancellationToken cancellation)
    {
        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", $"Bearer {await link.AccessTokenAsync(cancellation)}");
        await socket.ConnectAsync(LiveAddressOf(link.Settings.ServerAddress), cancellation);

        var sending = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
        sending.Writer.TryWrite(new Wire.Envelope { Attend = new Wire.Attend { VenueId = venueId.ToString(), Stage = stage, Granted = granted, Have = Have() } }.ToByteArray());
        (outgoing, IsConnected) = (sending, true);
        connected();

        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var speaking = SpeakAsync(socket, sending.Reader, either.Token);
        var listening = ListenAsync(socket, either.Token);
        var timing = AskTheTimeAsync(sending.Writer, either.Token);
        var first = await Task.WhenAny(speaking, listening);
        await either.CancelAsync();
        await timing;
        await first;
    }

    private static long LocalMs() => (long)Stopwatch.GetElapsedTime(0).TotalMilliseconds;

    private async Task AskTheTimeAsync(ChannelWriter<byte[]> sending, CancellationToken cancellation)
    {
        try
        {
            for (var asked = 0; ; asked++)
            {
                sending.TryWrite(new Wire.Envelope { Clock = new Wire.ClockSync { ClientSentMs = LocalMs() } }.ToByteArray());
                await Task.Delay(asked < FirstTimeChecks ? BetweenFirstTimeChecks : BetweenTimeChecks, cancellation);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task SpeakAsync(ClientWebSocket socket, ChannelReader<byte[]> sending, CancellationToken cancellation)
    {
        await foreach (var frame in sending.ReadAllAsync(cancellation))
        {
            await socket.SendAsync(frame, WebSocketMessageType.Binary, endOfMessage: true, cancellation);
        }
    }

    private async Task ListenAsync(ClientWebSocket socket, CancellationToken cancellation)
    {
        var buffer = new byte[LargestFrame];
        while (true)
        {
            var length = 0;
            ValueWebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer.AsMemory(length), cancellation);
                if (part.MessageType == WebSocketMessageType.Close)
                {
                    throw new WebSocketException("Lantern closed the connection.");
                }

                length += part.Count;
                if (length == buffer.Length && !part.EndOfMessage)
                {
                    throw new WebSocketException("Lantern sent a message that is too large.");
                }
            }
            while (!part.EndOfMessage);

            var envelope = Wire.Envelope.Parser.ParseFrom(buffer, 0, length);
            if (envelope.BodyCase == Wire.Envelope.BodyOneofCase.Clock)
            {
                Clock.Record(envelope.Clock.ClientSentMs, envelope.Clock.ServerReceivedMs, envelope.Clock.ServerSentMs, LocalMs());
                continue;
            }

            heard.Enqueue(envelope);
        }
    }

    private static Uri LiveAddressOf(string serverAddress)
    {
        var address = new UriBuilder(new Uri(new Uri(serverAddress.TrimEnd('/') + "/"), "v1/live"));
        address.Scheme = address.Scheme == Uri.UriSchemeHttps ? Uri.UriSchemeWss : Uri.UriSchemeWs;
        return address.Uri;
    }
}
