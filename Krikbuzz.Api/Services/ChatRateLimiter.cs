using System.Collections.Concurrent;

namespace Krikbuzz.Api.Services;

public sealed class ChatRateLimiter
{
    private readonly ConcurrentDictionary<
        Guid, Queue<DateTimeOffset>> _requests = new();

    private static readonly TimeSpan Window =
        TimeSpan.FromSeconds(10);

    private const int Limit = 5;

    public bool TryAcquire(Guid userId)
    {
        var queue = _requests.GetOrAdd(
            userId, _ => new Queue<DateTimeOffset>());

        lock (queue)
        {
            var now = DateTimeOffset.UtcNow;

            while (queue.Count > 0
                && now - queue.Peek() >= Window)
            {
                queue.Dequeue();
            }

            if (queue.Count >= Limit)
                return false;

            queue.Enqueue(now);
            return true;
        }
    }
}