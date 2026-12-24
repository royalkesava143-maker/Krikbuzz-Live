using Krikbuzz.Api.Data;
using Krikbuzz.Api.WebSockets;
using Microsoft.EntityFrameworkCore;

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
        logger.LogInformation(
            "Local AI commentary worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processed = await ProcessAsync(
                    stoppingToken);

                if (!processed)
                {
                    await Task.Delay(
                        TimeSpan.FromMilliseconds(500),
                        stoppingToken);
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex, "AI commentary worker failed.");

                try
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds(3),
                        stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        logger.LogInformation(
            "Local AI commentary worker stopped.");
    }

    private async Task<bool> ProcessAsync(
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        var ai = scope.ServiceProvider
            .GetRequiredService<AiCommentaryService>();

        var now = DateTime.UtcNow;

        var recentWindow = Math.Clamp(
            configuration.GetValue(
                "Ollama:RecentWindowSeconds", 30),
            10, 300);

        var recentCutoff = now.AddSeconds(-recentWindow);

        var pending = db.Balls.Where(b =>
            b.MatchId == "demo" &&
            !b.IsAiCommentary &&
            (b.AiNextAttemptAt == null ||
             b.AiNextAttemptAt <= now));

        var ball = await pending
            .Where(b => b.CreatedAt >= recentCutoff)
            .OrderBy(b => b.Seq)
            .FirstOrDefaultAsync(cancellationToken);

        ball ??= await pending
            .OrderBy(b => b.Seq)
            .FirstOrDefaultAsync(cancellationToken);

        if (ball is null)
        {
            return false;
        }

        var results = await ai.GenerateBatchAsync(
            [ball], cancellationToken);

        ball.AiAttempts++;

        if (results.TryGetValue(
                ball.Seq, out var commentary))
        {
            ball.Commentary = commentary;
            ball.IsAiCommentary = true;
            ball.AiNextAttemptAt = null;

            await db.SaveChangesAsync(cancellationToken);

            await hub.PublishAsync(ball.MatchId, new
            {
                type = "commentary",
                matchId = ball.MatchId,
                seq = ball.Seq,
                commentary = ball.Commentary,
                isAiCommentary = true
            });
        }
        else
        {
            var retrySeconds = Math.Min(
                3600,
                15 * Math.Pow(
                    2, Math.Min(ball.AiAttempts - 1, 8)));

            ball.AiNextAttemptAt = DateTime.UtcNow
                .AddSeconds(retrySeconds);

            await db.SaveChangesAsync(cancellationToken);

            await Task.Delay(
                TimeSpan.FromSeconds(2),
                cancellationToken);
        }

        return true;
    }
}
