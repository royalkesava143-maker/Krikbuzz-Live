using Krikbuzz.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Krikbuzz.Api.Services;

public sealed class LeaderboardService
{
    public static async Task<object> GetAsync(
        AppDbContext db,
        string matchId,
        CancellationToken ct = default)
    {
        var rows = await (
            from prediction in db.Predictions
            join user in db.Users
                on prediction.UserId equals user.Id
            where prediction.MatchId == matchId
            group prediction by new
            {
                user.Id,
                user.Name
            }
            into grouped
            select new
            {
                UserId = grouped.Key.Id,
                Name = grouped.Key.Name,

                Points = grouped.Sum(p =>
                    p.IsCancelled ? 0 : p.Points),

                Predictions = grouped.Count(p =>
                    !p.IsCancelled),

                Scored = grouped.Count(p =>
                    p.IsScored && !p.IsCancelled),

                Correct = grouped.Count(p =>
                    p.IsScored &&
                    !p.IsCancelled &&
                    p.Points == 10),

                Cancelled = grouped.Count(p =>
                    p.IsCancelled)
            })
            .OrderByDescending(x => x.Points)
            .ThenByDescending(x => x.Correct)
            .ThenBy(x => x.Name)
            .ThenBy(x => x.UserId)
            .ToListAsync(ct);

        return rows.Select((row, index) => new
        {
            Rank = index + 1,
            row.UserId,
            row.Name,
            row.Points,
            row.Predictions,
            row.Scored,
            row.Correct,
            row.Cancelled
        }).ToList();
    }
}