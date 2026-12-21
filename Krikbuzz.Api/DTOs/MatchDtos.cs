using System.ComponentModel.DataAnnotations;

namespace Krikbuzz.Api.DTOs;

public record PredictionRequest(
    [Range(1, int.MaxValue)] int Innings,
    [Range(0, int.MaxValue)] int Over,
    [Required] string Bucket
);

public record ChatRequest(
    [Required, MaxLength(500)] string Text
);

public record AskRequest(
    [Required, MaxLength(500)] string Question
);