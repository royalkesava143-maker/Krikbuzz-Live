using Microsoft.EntityFrameworkCore;
using Krikbuzz.Api.Data;
using Krikbuzz.Api.Models;
using Krikbuzz.Api.WebSockets;

namespace Krikbuzz.Api.Services;

public sealed class AiInningsSummaryWorker(
    IServiceScopeFactory scopeFactory,
    MatchSocketHub hub,
    ILogger<AiInningsSummaryWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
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
                    "Innings summary worker error: {Type}",
                    ex.GetType().Name);
            }

            await Task.Delay(
                TimeSpan.FromSeconds(30),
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
            .GetRequiredService<AiInningsSummaryService>();

        var pending = await (
            from b in db.Balls
            join m in db.Matches
                on b.MatchId equals m.Id
            where
                (b.Innings < m.Innings ||
                 b.TotalWickets >= 10 ||
                 b.LegalBalls >= m.TotalOvers * 6)
                && !db.InningsSummaries.Any(s =>
                    s.MatchId == b.MatchId &&
                    s.Innings == b.Innings)
            select new
            {
                b.MatchId,
                b.Innings
            })
            .Distinct()
            .OrderByDescending(x => x.Innings)
            .FirstOrDefaultAsync(ct);

        if (pending is null)
            return;

        var result = await ai.GenerateAsync(
            pending.MatchId,
            pending.Innings,
            ct);

        if (string.IsNullOrWhiteSpace(result))
            return;

        var lines = result.Split(
            '\n',
            StringSplitOptions.RemoveEmptyEntries |
            StringSplitOptions.TrimEntries);

        if (lines.Length != 3)
            return;

        var summary = new InningsSummary
        {
            MatchId = pending.MatchId,
            Innings = pending.Innings,
            Highlights = string.Join("\n", lines),
            IsAiGenerated = true,
            CreatedAt = DateTime.UtcNow
        };

        db.InningsSummaries.Add(summary);

        await db.SaveChangesAsync(ct);

        await hub.PublishAsync(summary.MatchId, new
        {
            type = "innings_summary",
            matchId = summary.MatchId,
            innings = summary.Innings,
            highlights = lines,
            isAiGenerated = true
        });
    }
}
