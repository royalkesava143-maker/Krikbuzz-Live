using StackExchange.Redis;

namespace Krikbuzz.Api.Services;

public sealed class ChatRateLimiter(IConnectionMultiplexer redis)
{
    private const string Script = """
        local t = redis.call('TIME')
        local now = tonumber(t[1]) * 1000 + math.floor(tonumber(t[2]) / 1000)
        redis.call('ZREMRANGEBYSCORE', KEYS[1], '-inf', now - 10000)
        if redis.call('ZCARD', KEYS[1]) >= 5 then return 0 end
        redis.call('ZADD', KEYS[1], now, ARGV[1])
        redis.call('PEXPIRE', KEYS[1], 10000)
        return 1
        """;

    public async Task<bool> TryAcquireAsync(Guid userId)
    {
        var result = await redis.GetDatabase().ScriptEvaluateAsync(
            Script,
            new RedisKey[] { $"krikbuzz:chat:rate:{userId:N}" },
            new RedisValue[] { Guid.NewGuid().ToString("N") });
        return (long)result == 1;
    }
}
