namespace Krikbuzz.Api.Models;

public class Ball
{
    public long Id { get; set; }
    public string MatchId { get; set; } = string.Empty;
    public long Seq { get; set; }
    public int Innings { get; set; }
    public int Over { get; set; }
    public int BallNumber { get; set; }
    public string Batter { get; set; } = string.Empty;
    public string Bowler { get; set; } = string.Empty;
    public int Runs { get; set; }
    public int Extras { get; set; }
    public string ExtraType { get; set; } = string.Empty;
    public bool IsWicket { get; set; }
    public bool IsLegal { get; set; } = true;
    public int TotalRuns { get; set; }
    public int TotalWickets { get; set; }
    public int LegalBalls { get; set; }
    public string Commentary { get; set; } = string.Empty;
    public bool IsAiCommentary { get; set; }
    public int AiAttempts { get; set; }
    public DateTime? AiNextAttemptAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}