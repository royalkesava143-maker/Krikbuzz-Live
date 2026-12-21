
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Krikbuzz.Api.WebSockets;

public sealed class MatchSocketHub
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

    public void Publish(string matchId, object message)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);

        foreach (var subscriber in _subscribers.Values)
        {
            if (subscriber.MatchId != matchId)
                continue;

            if (!subscriber.Messages.Writer.TryWrite(json))
            {
                Unsubscribe(subscriber.Id);
            }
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
