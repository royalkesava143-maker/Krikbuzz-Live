namespace Krikbuzz.Api.Models;

public class Match
{
    public string Id { get; set; } = string.Empty;
    public string TeamA { get; set; } = string.Empty;
    public string TeamB { get; set; } = string.Empty;
    public string BattingTeam { get; set; } = string.Empty;
    public int Innings { get; set; } = 1;
    public int Runs { get; set; }
    public int Wickets { get; set; }
    public int LegalBalls { get; set; }
    public int TotalOvers { get; set; } = 20;
    public long LastSeq { get; set; }
    public string Status { get; set; } = "live";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}