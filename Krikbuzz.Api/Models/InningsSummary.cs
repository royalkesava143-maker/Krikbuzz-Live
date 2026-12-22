namespace Krikbuzz.Api.Models;

public sealed class InningsSummary
{
    public long Id { get; set; }

    public string MatchId { get; set; } = "";

    public int Innings { get; set; }

    public string Highlights { get; set; } = "";

    public bool IsAiGenerated { get; set; }

    public DateTime CreatedAt { get; set; }
        = DateTime.UtcNow;
}
