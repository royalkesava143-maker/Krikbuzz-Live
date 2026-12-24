using System.Text.Json;
using System.Threading.Channels;
using Krikbuzz.Api.DTOs;
using StackExchange.Redis;
using WebPush;

namespace Krikbuzz.Api.Services;

public sealed record PushRegistration(string Endpoint, string P256dh, string Auth);

public sealed class WicketPushService(IConnectionMultiplexer redis, IConfiguration config,
    ILogger<WicketPushService> logger) : BackgroundService
{
    private const string Key = "krikbuzz:push:subscriptions:v1";
    private readonly Channel<BallEvent> queue = Channel.CreateBounded<BallEvent>(128);
    public string PublicKey => config["Push:PublicKey"] ?? "";
    public bool Enabled => PublicKey.Length > 0 && !string.IsNullOrWhiteSpace(config["Push:PrivateKey"]);
    public void Enqueue(BallEvent ball)
    {
        if (Enabled && !queue.Writer.TryWrite(ball)) logger.LogWarning("Wicket push queue full.");
    }
    public static bool Valid(PushRegistration registration)
    {
        if (!Uri.TryCreate(registration.Endpoint, UriKind.Absolute, out var uri) ||
            uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            uri.Fragment.Length != 0 || registration.Endpoint.Length > 2048) return false;
        var host = uri.IdnHost.ToLowerInvariant();
        if (!(host == "fcm.googleapis.com" || host == "updates.push.services.mozilla.com" ||
            host == "web.push.apple.com" || host.EndsWith(".notify.windows.com", StringComparison.Ordinal))) return false;
        return ValidKey(registration.P256dh, 65) && ValidKey(registration.Auth, 16);
    }
    private static bool ValidKey(string? value, int length)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 100) return false;
        try { return Convert.FromBase64String(value.Replace('-', '+').Replace('_', '/').PadRight((value.Length + 3) / 4 * 4, '=')).Length == length; }
        catch (FormatException) { return false; }
    }
    public Task<bool> SaveAsync(Guid user, PushRegistration registration) =>
        redis.GetDatabase().HashSetAsync(Key, user.ToString(), JsonSerializer.Serialize(registration));
    public Task<bool> RemoveAsync(Guid user) => redis.GetDatabase().HashDeleteAsync(Key, user.ToString());
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await foreach (var ball in queue.Reader.ReadAllAsync(ct))
        {
            try
            {
                var entries = await redis.GetDatabase().HashGetAllAsync(Key);
                var vapid = new VapidDetails(config["Push:Subject"] ?? "mailto:admin@krikbuzz.example", PublicKey, config["Push:PrivateKey"]!);
                var payload = JsonSerializer.Serialize(new { title = "Wicket!", body = $"{ball.Batter} dismissed. Score: {ball.TotalRuns}/{ball.TotalWickets}", tag = $"wicket-{ball.Seq}" });
                await Parallel.ForEachAsync(entries, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, async (entry, token) =>
                {
                    try
                    {
                        var registration = JsonSerializer.Deserialize<PushRegistration>(entry.Value.ToString());
                        if (registration is null || !Valid(registration)) return;
                        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };
                        using var client = new WebPushClient(http);
                        await client.SendNotificationAsync(new PushSubscription(registration.Endpoint, registration.P256dh, registration.Auth), payload, vapid, cancellationToken: token);
                    }
                    catch (WebPushException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Gone or System.Net.HttpStatusCode.NotFound)
                    {
                        // Remove only the expired registration, not a replacement saved concurrently.
                        await redis.GetDatabase().ScriptEvaluateAsync("if redis.call('HGET',KEYS[1],ARGV[1]) == ARGV[2] then return redis.call('HDEL',KEYS[1],ARGV[1]) end return 0", new RedisKey[] { Key }, new RedisValue[] { entry.Name, entry.Value });
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested) { logger.LogWarning("Push delivery failed: {Type}", ex.GetType().Name); }
                });
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogWarning("Wicket push processing failed: {Type}", ex.GetType().Name); }
        }
    }
}
