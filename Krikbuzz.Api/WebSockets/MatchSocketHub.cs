using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using StackExchange.Redis;

namespace Krikbuzz.Api.WebSockets;

public sealed class MatchSocketHub(IConnectionMultiplexer redis, ILogger<MatchSocketHub> logger)
{
    private readonly ConcurrentDictionary<Guid, Subscriber>
        _subscribers = new();

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    public sealed record Subscriber(
        Guid Id,
        string MatchId,
        Channel<string> Messages);

    public Subscriber Subscribe(string matchId)
    {
        var channel = Channel.CreateBounded<string>(
            new BoundedChannelOptions(512)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait
            });

        var subscriber = new Subscriber(
            Guid.NewGuid(),
            matchId,
            channel);

        _subscribers[subscriber.Id] = subscriber;

        return subscriber;
    }

    public void Unsubscribe(Guid id)
    {
        if (_subscribers.TryRemove(id, out var subscriber))
        {
            subscriber.Messages.Writer.TryComplete();
        }
    }

    private static readonly RedisChannel EventsChannel =
        RedisChannel.Literal("krikbuzz:events:v1");

    private sealed record Envelope(string MatchId, string Json);

    public async Task StartAsync()
    {
        redis.ConnectionFailed += (_, _) => DisconnectAll();
        redis.ConnectionRestored += (_, _) => DisconnectAll();
        var queue = await redis.GetSubscriber().SubscribeAsync(EventsChannel);
        queue.OnMessage(message =>
        {
            try
            {
                var envelope = JsonSerializer.Deserialize<Envelope>(
                    message.Message.ToString(), JsonOptions);
                if (envelope is not null)
                    Deliver(envelope.MatchId, envelope.Json);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Redis event processing failed.");
                DisconnectAll();
            }
        });
    }

    public async Task PublishAsync(string matchId, object message)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);
        try
        {
            await redis.GetSubscriber().PublishAsync(EventsChannel,
                JsonSerializer.Serialize(new Envelope(matchId, json), JsonOptions));
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Redis publish failed; clients must reconnect.");
            DisconnectAll();
        }
    }

    private void DisconnectAll()
    {
        foreach (var id in _subscribers.Keys) Unsubscribe(id);
    }

    private void Deliver(string matchId, string json)
    {
        foreach (var subscriber in _subscribers.Values)
        {
            if (subscriber.MatchId != matchId) continue;
            if (!subscriber.Messages.Writer.TryWrite(json))
                Unsubscribe(subscriber.Id);
        }
    }

    public static Task SendAsync(
        WebSocket socket,
        object message,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);

        return SendTextAsync(socket, json, cancellationToken);
    }

    public static async Task SendTextAsync(
        WebSocket socket,
        string json,
        CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(json);

        await socket.SendAsync(
            new ArraySegment<byte>(bytes),
            WebSocketMessageType.Text,
            true,
            cancellationToken);
    }
}
