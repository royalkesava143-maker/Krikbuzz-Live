using Krikbuzz.Api.Data;
using Krikbuzz.Api.DTOs;
using Krikbuzz.Api.Models;
using Krikbuzz.Api.WebSockets;
using Microsoft.EntityFrameworkCore;

namespace Krikbuzz.Api.Services;

public sealed class MatchEngine(
    IServiceScopeFactory scopeFactory,
    MatchSocketHub socketHub,
    MatchWriteLock writeLock, WicketPushService push)
{

    private static readonly string[] IndiaBatters =
    {
        "India Batter 1", "India Batter 2",
        "India Batter 3", "India Batter 4",
        "India Batter 5", "India Batter 6",
        "India Batter 7", "India Batter 8",
        "India Batter 9", "India Batter 10",
        "India Batter 11"
    };

    private static readonly string[] AustraliaBatters =
    {
        "Australia Batter 1", "Australia Batter 2",
        "Australia Batter 3", "Australia Batter 4",
        "Australia Batter 5", "Australia Batter 6",
        "Australia Batter 7", "Australia Batter 8",
        "Australia Batter 9", "Australia Batter 10",
        "Australia Batter 11"
    };

    public async Task<BallEvent?> GenerateBallAsync(
        string matchId,
        CancellationToken cancellationToken = default)
    {
        await using var lease = await writeLock.AcquireAsync(matchId, cancellationToken);
        {
            using var scope = scopeFactory.CreateScope();

            var db = scope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            var match = await db.Matches
                .SingleOrDefaultAsync(
                    x => x.Id == matchId,
                    cancellationToken);

            if (match is null)
                return null;

            if (match.LegalBalls >= match.TotalOvers * 6 ||
                match.Wickets >= 10)
            {
                match.Innings++;

                match.BattingTeam =
                    match.BattingTeam == match.TeamA
                        ? match.TeamB
                        : match.TeamA;

                match.Runs = 0;
                match.Wickets = 0;
                match.LegalBalls = 0;
            }

            var over = match.LegalBalls / 6;
            var ballNumber = match.LegalBalls % 6 + 1;

            var batters = match.BattingTeam == match.TeamA
                ? IndiaBatters
                : AustraliaBatters;

            var batter = batters[Math.Min(
                match.Wickets, batters.Length - 1)];

            var bowlingTeam =
                match.BattingTeam == match.TeamA
                    ? match.TeamB
                    : match.TeamA;

            var bowler =
                $"{bowlingTeam} Bowler {over % 5 + 1}";

            var outcome = Random.Shared.Next(100);

            var runs = 0;
            var extras = 0;
            var extraType = "";
            var isLegal = true;
            var isWicket = false;

            if (outcome < 5)
            {
                extras = 1;
                extraType = "wide";
                isLegal = false;
            }
            else if (outcome < 7)
            {
                extras = 1;
                extraType = "no-ball";
                isLegal = false;
            }
            else if (outcome < 12)
            {
                isWicket = true;
            }
            else if (outcome < 37)
            {
                runs = 0;
            }
            else if (outcome < 67)
            {
                runs = 1;
            }
            else if (outcome < 80)
            {
                runs = 2;
            }
            else if (outcome < 83)
            {
                runs = 3;
            }
            else if (outcome < 95)
            {
                runs = 4;
            }
            else
            {
                runs = 6;
            }

            match.Runs += runs + extras;

            if (isLegal)
                match.LegalBalls++;

            if (isWicket)
                match.Wickets++;

            match.LastSeq++;
            match.Status = "live";

            var commentary = isWicket
                ? $"{bowler} takes the wicket of {batter}!"
                : !isLegal
                    ? $"{bowler} delivers a {extraType}."
                    : runs switch
                    {
                        0 => $"{batter} plays a dot ball.",
                        4 => $"Four runs for {batter}!",
                        6 => $"Six runs for {batter}!",
                        _ => $"{batter} scores {runs} run(s)."
                    };

            var ball = new Ball
            {
                MatchId = match.Id,
                Seq = match.LastSeq,
                Innings = match.Innings,
                Over = over,
                BallNumber = ballNumber,
                Batter = batter,
                Bowler = bowler,
                Runs = runs,
                Extras = extras,
                ExtraType = extraType,
                IsWicket = isWicket,
                IsLegal = isLegal,
                TotalRuns = match.Runs,
                TotalWickets = match.Wickets,
                LegalBalls = match.LegalBalls,
                Commentary = commentary,
                CreatedAt = DateTime.UtcNow
            };

            db.Balls.Add(ball);

            bool leaderboardChanged =
                await PredictionService.ScoreOverAsync(
                    db, ball, cancellationToken);

            await db.SaveChangesAsync(cancellationToken);

            var ballEvent = BallEvent.FromBall(ball);

            await socketHub.PublishAsync(matchId, ballEvent);
            if (ball.IsWicket) push.Enqueue(ballEvent);

            if (leaderboardChanged)
            {
                var leaderboard =
                    await LeaderboardService.GetAsync(
                        db, matchId, cancellationToken);

                await socketHub.PublishAsync(matchId, new
                {
                    type = "leaderboard",
                    matchId,
                    leaderboard
                });
            }

            return ballEvent;
        }
    }
}
