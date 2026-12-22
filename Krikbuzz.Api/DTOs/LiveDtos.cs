
using Krikbuzz.Api.Models;

namespace Krikbuzz.Api.DTOs;

public sealed record BallEvent(
    string Type,
    string MatchId,
    long Seq,
    int Innings,
    int Over,
    int BallNumber,
    string Batter,
    string Bowler,
    int Runs,
    int Extras,
    string ExtraType,
    bool IsWicket,
    bool IsLegal,
    int TotalRuns,
    int TotalWickets,
    int LegalBalls,
    string Overs,
    double RunRate,
    string Commentary,
    bool IsAiCommentary,
    DateTime CreatedAt)
{
    public static BallEvent FromBall(Ball ball)
    {
        return new BallEvent(
            "ball",
            ball.MatchId,
            ball.Seq,
            ball.Innings,
            ball.Over,
            ball.BallNumber,
            ball.Batter,
            ball.Bowler,
            ball.Runs,
            ball.Extras,
            ball.ExtraType,
            ball.IsWicket,
            ball.IsLegal,
            ball.TotalRuns,
            ball.TotalWickets,
            ball.LegalBalls,
            $"{ball.LegalBalls / 6}.{ball.LegalBalls % 6}",
            ball.LegalBalls == 0
                ? 0
                : Math.Round(ball.TotalRuns * 6.0 / ball.LegalBalls, 2),
            ball.Commentary,
            ball.IsAiCommentary,
            ball.CreatedAt);
    }
}

public sealed record MatchScore(
    string Id,
    string TeamA,
    string TeamB,
    string BattingTeam,
    int Innings,
    int Runs,
    int Wickets,
    int LegalBalls,
    int TotalOvers,
    string Overs,
    double RunRate,
    long LastSeq,
    string Status)
{
    public static MatchScore FromMatch(Match match)
    {
        return new MatchScore(
            match.Id,
            match.TeamA,
            match.TeamB,
            match.BattingTeam,
            match.Innings,
            match.Runs,
            match.Wickets,
            match.LegalBalls,
            match.TotalOvers,
            $"{match.LegalBalls / 6}.{match.LegalBalls % 6}",
            match.LegalBalls == 0
                ? 0
                : Math.Round(match.Runs * 6.0 / match.LegalBalls, 2),
            match.LastSeq,
            match.Status);
    }
}
