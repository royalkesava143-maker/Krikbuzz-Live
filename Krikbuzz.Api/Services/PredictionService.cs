using Krikbuzz.Api.Data;
using Krikbuzz.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Krikbuzz.Api.Services;

public sealed class PredictionService
{
    private static readonly string[] Buckets =
        ["0-5", "6-10", "11+"];

    public static bool IsValidBucket(string bucket)
    {
        return Array.IndexOf(Buckets, bucket) >= 0;
    }

    public static string GetBucket(int runs)
    {
        return runs <= 5 ? "0-5" :
               runs <= 10 ? "6-10" : "11+";
    }

    public static int CalculatePoints(
        string predictedBucket, int actualRuns)
    {
        int predicted = Array.IndexOf(
            Buckets, predictedBucket);

        int actual = Array.IndexOf(
            Buckets, GetBucket(actualRuns));

        if (predicted < 0)
            return 0;

        int difference = Math.Abs(predicted - actual);

        return difference switch
        {
            0 => 10,
            1 => 3,
            _ => 0
        };
    }

    public static async Task<(int Innings, int Over)>
        GetNextOverAsync(
            AppDbContext db,
            Match match,
            CancellationToken ct)
    {
        if (match.LegalBalls >= match.TotalOvers * 6 ||
            match.Wickets >= 10)
        {
            return (match.Innings + 1, 0);
        }

        int currentOver = match.LegalBalls / 6;

        bool started = await db.Balls.AnyAsync(
            b => b.MatchId == match.Id &&
                 b.Innings == match.Innings &&
                 b.Over == currentOver, ct);

        int nextOver = started
            ? currentOver + 1
            : currentOver;

        if (nextOver >= match.TotalOvers)
            return (match.Innings + 1, 0);

        return (match.Innings, nextOver);
    }

    public static async Task<bool> ScoreOverAsync(
        AppDbContext db,
        Ball ball,
        CancellationToken ct)
    {
        bool completed =
            ball.IsLegal &&
            ball.LegalBalls % 6 == 0;

        bool inningsEnded =
            ball.TotalWickets >= 10;

        if (!completed && !inningsEnded)
            return false;

        var predictions = await db.Predictions
            .Where(p =>
                p.MatchId == ball.MatchId &&
                p.Innings == ball.Innings &&
                p.Over == ball.Over &&
                !p.IsScored &&
                !p.IsCancelled)
            .ToListAsync(ct);

        bool changed = false;

        if (predictions.Count > 0)
        {
            int previousRuns = await db.Balls
                .Where(b =>
                    b.MatchId == ball.MatchId &&
                    b.Innings == ball.Innings &&
                    b.Over == ball.Over &&
                    b.Seq < ball.Seq)
                .SumAsync(b => b.Runs + b.Extras, ct);

            int actualRuns =
                previousRuns + ball.Runs + ball.Extras;

            foreach (var prediction in predictions)
            {
                prediction.Points = CalculatePoints(
                    prediction.Bucket, actualRuns);

                prediction.IsScored = true;
            }

            changed = true;
        }

        if (inningsEnded)
        {
            var cancelled = await db.Predictions
                .Where(p =>
                    p.MatchId == ball.MatchId &&
                    p.Innings == ball.Innings &&
                    p.Over > ball.Over &&
                    !p.IsScored &&
                    !p.IsCancelled)
                .ToListAsync(ct);

            foreach (var prediction in cancelled)
            {
                prediction.IsCancelled = true;
                prediction.Points = 0;
            }

            if (cancelled.Count > 0)
                changed = true;
        }

        return changed;
    }
}