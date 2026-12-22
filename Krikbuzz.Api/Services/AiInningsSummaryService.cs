using Microsoft.EntityFrameworkCore;
using Krikbuzz.Api.Data;
using System.Text.Json;

namespace Krikbuzz.Api.Services;

public sealed class AiInningsSummaryService(
    AppDbContext db,
    GeminiService gemini)
{
    public async Task<string?> GenerateAsync(
        string matchId,
        int innings,
        CancellationToken ct = default)
    {
        var balls = await db.Balls
            .AsNoTracking()
            .Where(b =>
                b.MatchId == matchId &&
                b.Innings == innings)
            .OrderBy(b => b.Seq)
            .ToListAsync(ct);

        if (balls.Count == 0)
            return null;

        var lastBall = balls[^1];

        var facts = new
        {
            Innings = innings,
            FinalRuns = lastBall.TotalRuns,
            FinalWickets = lastBall.TotalWickets,
            LegalBalls = lastBall.LegalBalls,
            Fours = balls.Count(b => b.Runs == 4),
            Sixes = balls.Count(b => b.Runs == 6),
            Extras = balls.Sum(b => b.Extras),

            OverSummaries = balls
                .GroupBy(b => b.Over)
                .Select(g => new
                {
                    Over = g.Key,
                    Runs = g.Sum(b => b.Runs + b.Extras),
                    Wickets = g.Count(b => b.IsWicket)
                })
                .ToArray()
        };

        var prompt = $"""
            You are a cricket innings analyst.

            Generate exactly three concise innings highlights.

            Rules:
            - Use only the supplied verified data.
            - Do not invent players or statistics.
            - Do not invent events.
            - Each highlight must be one short sentence.
            - Return exactly three lines.

            Verified innings data:
            {JsonSerializer.Serialize(facts)}
            """;

        return await gemini.GenerateAsync(prompt, ct);
    }
}
