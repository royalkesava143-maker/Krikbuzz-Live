namespace Krikbuzz.Api.Models;

public class Prediction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string MatchId { get; set; } = string.Empty;
    public int Innings { get; set; }
    public int Over { get; set; }
    public string Bucket { get; set; } = string.Empty;
    public int Points { get; set; }
    public bool IsScored { get; set; }

    public bool IsCancelled { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}