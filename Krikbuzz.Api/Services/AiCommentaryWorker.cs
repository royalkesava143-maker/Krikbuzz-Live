using Microsoft.EntityFrameworkCore;
using Krikbuzz.Api.Data;
using Krikbuzz.Api.WebSockets;

namespace Krikbuzz.Api.Services;

public sealed class AiCommentaryWorker(
    IServiceScopeFactory scopeFactory,
    MatchSocketHub hub,
    IConfiguration configuration,
    ILogger<AiCommentaryWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        var interval = Math.Clamp(
            configuration.GetValue(
                "Gemini:CommentaryIntervalSeconds", 20),
            5, 300);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    "Commentary worker error: {Type}",
                    ex.GetType().Name);
            }

            await Task.Delay(
                TimeSpan.FromSeconds(interval),
                stoppingToken);
        }
    }

    private async Task ProcessAsync(
        CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        var ai = scope.ServiceProvider
            .GetRequiredService<AiCommentaryService>();

        var now = DateTime.UtcNow;

        var batchSize = Math.Clamp(
            configuration.GetValue(
                "Gemini:CommentaryBatchSize", 10),
            1, 20);

        var balls = await db.Balls
            .Where(b =>
                b.MatchId == "demo" &&
                !b.IsAiCommentary &&
                (b.AiNextAttemptAt == null ||
                 b.AiNextAttemptAt <= now))
            .OrderByDescending(b => b.Seq)
            .Take(batchSize)
            .ToListAsync(ct);

        if (balls.Count == 0)
            return;

        balls = balls.OrderBy(b => b.Seq).ToList();

        var results = await ai.GenerateBatchAsync(
            balls, ct);

        foreach (var ball in balls)
        {
            ball.AiAttempts++;

            if (results.TryGetValue(
                ball.Seq, out var commentary))
            {
                ball.Commentary = commentary;
                ball.IsAiCommentary = true;
                ball.AiNextAttemptAt = null;
            }
            else
            {
                var delay = Math.Min(
                    3600,
                    60 * Math.Pow(
                        2,
                        Math.Min(ball.AiAttempts - 1, 6)));

                ball.AiNextAttemptAt =
                    DateTime.UtcNow.AddSeconds(delay);
            }
        }

        await db.SaveChangesAsync(ct);

        foreach (var ball in balls
            .Where(b => b.IsAiCommentary))
        {
            hub.Publish(ball.MatchId, new
            {
                type = "commentary",
                matchId = ball.MatchId,
                seq = ball.Seq,
                commentary = ball.Commentary,
                isAiCommentary = true
            });
        }
    }
}
