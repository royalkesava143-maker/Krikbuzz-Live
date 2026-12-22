using Krikbuzz.Api.Models;

namespace Krikbuzz.Api.Services;

public sealed class AiCommentaryService
{
    private readonly OllamaService _ollama;

    public AiCommentaryService(
        IConfiguration configuration,
        ILogger<OllamaService> logger)
    {
        _ollama = new OllamaService(
            configuration, logger);
    }

    public async Task<Dictionary<long, string>>
        GenerateBatchAsync(
            IReadOnlyList<Ball> balls,
            CancellationToken cancellationToken = default)
    {
        var results = new Dictionary<long, string>();

        foreach (var ball in balls)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var commentary = await GenerateAsync(
                ball, cancellationToken);

            if (commentary is not null)
            {
                results[ball.Seq] = commentary;
            }
        }

        return results;
    }

    private async Task<string?> GenerateAsync(
        Ball ball,
        CancellationToken cancellationToken)
    {
        var options = BuildOptions(ball);

        var prompt = $"""
            Choose the best wording for this cricket delivery.

            Delivery facts:
            Batter: {ball.Batter}
            Bowler: {ball.Bowler}
            Runs: {ball.Runs}
            Extras: {ball.Extras}
            Extra type: {ball.ExtraType}
            Wicket: {ball.IsWicket}
            Total score: {ball.TotalRuns}/{ball.TotalWickets}

            A: {options[0]}
            B: {options[1]}
            C: {options[2]}

            Return only A, B or C.
            """;

        var answer = await _ollama.GenerateAsync(
            prompt, cancellationToken);

        if (string.IsNullOrWhiteSpace(answer))
        {
            return null;
        }

        return answer.Trim().ToUpperInvariant() switch
        {
            "A" => options[0],
            "B" => options[1],
            "C" => options[2],
            _ => null
        };
    }

    private static string[] BuildOptions(Ball ball)
    {
        var score = $"{ball.TotalRuns}/{ball.TotalWickets}";

        if (ball.IsWicket)
        {
            return
            [
                $"Wicket! {ball.Batter} is dismissed. Score: {score}.",
                $"{ball.Bowler} takes a wicket. Score: {score}.",
                $"Another wicket falls. The score is {score}."
            ];
        }

        if (!ball.IsLegal)
        {
            var delivery = ball.ExtraType switch
            {
                "wide" => "Wide",
                "no-ball" => "No-ball",
                "noball" => "No-ball",
                _ => "Illegal delivery"
            };

            return
            [
                $"{delivery}! {ball.Extras} extra run(s). Score: {score}.",
                $"{delivery} adds {ball.Extras} extra run(s). Total: {score}.",
                $"Extra run(s) from a {delivery.ToLowerInvariant()}. Score: {score}."
            ];
        }

        if (ball.Runs == 0 && ball.Extras == 0)
        {
            return
            [
                $"Dot ball from {ball.Bowler}. Score: {score}.",
                $"No run from {ball.Batter}. Total remains {score}.",
                $"A scoreless delivery. The score stays {score}."
            ];
        }

        if (ball.Runs == 4 && ball.Extras == 0)
        {
            return
            [
                $"Four runs for {ball.Batter}! Score: {score}.",
                $"{ball.Batter} adds four runs. Total: {score}.",
                $"Four more runs take the score to {score}."
            ];
        }

        if (ball.Runs == 6 && ball.Extras == 0)
        {
            return
            [
                $"Six runs for {ball.Batter}! Score: {score}.",
                $"{ball.Batter} adds six runs. Total: {score}.",
                $"Six more runs take the score to {score}."
            ];
        }

        var total = ball.Runs + ball.Extras;
        var runLabel = total == 1 ? "run" : "runs";

        return
        [
            $"{total} {runLabel} added from the delivery. Score: {score}.",
            $"The delivery produces {total} {runLabel}. Total: {score}.",
            $"The score moves to {score} after {total} more {runLabel}."
        ];
    }
}