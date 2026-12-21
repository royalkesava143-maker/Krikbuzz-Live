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
        var scores = await (
            from prediction in db.Predictions
            join user in db.Users
                on prediction.UserId equals user.Id
            where prediction.MatchId == matchId
            group prediction by new
            {
                user.Id,
                user.Name
            }
            into g
            select new
            {
                userId = g.Key.Id,
                name = g.Key.Name,
                points = g.Sum(p => p.Points),
                predictions = g.Count(),
                scored = g.Count(p => p.IsScored),
                correct = g.Count(p =>
                    p.IsScored && p.Points == 10)
            })
            .OrderByDescending(x => x.points)
            .ThenByDescending(x => x.correct)
            .ThenBy(x => x.name)
            .ThenBy(x => x.userId)
            .ToListAsync(ct);

        return scores.Select((x, index) => new
        {
            rank = index + 1,
            x.userId,
            x.name,
            x.points,
            x.predictions,
            x.scored,
            x.correct
        }).ToList();
    }
}