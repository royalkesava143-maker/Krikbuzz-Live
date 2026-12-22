using System.Text.RegularExpressions;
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

    public async Task<Dictionary<long, string>> GenerateBatchAsync(
        IReadOnlyList<Ball> balls,
        CancellationToken cancellationToken = default)
    {
        var results = new Dictionary<long, string>();

        foreach (var ball in balls)
        {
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
        var (fact, pattern) = GetDeliveryRules(ball);

        if (string.IsNullOrWhiteSpace(pattern))
        {
            return null;
        }

        var prompt =
            $"Write a short cricket commentary for: {fact}. Return JSON.";

        var generated = await _ollama.GenerateAsync(
            prompt,
            pattern,
            cancellationToken);

        if (string.IsNullOrWhiteSpace(generated))
        {
            return null;
        }

        generated = generated.Trim();

        if (generated.Length > 100 ||
            generated.Contains('\n') ||
            generated.Contains('\r'))
        {
            return null;
        }

        var valid = Regex.IsMatch(
            generated,
            pattern,
            RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(100));

        if (!valid)
        {
            return null;
        }

        var sentence = generated.TrimEnd('.', '!');

        if (ball.Extras > 0)
        {
            var unit = ball.Extras == 1
                ? "extra"
                : "extras";

            sentence += $". {ball.Extras} {unit}";
        }

        return $"{sentence}. Score: " +
               $"{ball.TotalRuns}/{ball.TotalWickets}.";
    }

    private static (string Fact, string Pattern)
        GetDeliveryRules(Ball ball)
    {
        if (ball.IsWicket)
        {
            return (
                "Wicket",
                @"^(Wicket|A wicket falls|The batter is dismissed)[.!]?$"
            );
        }

        if (!ball.IsLegal)
        {
            return ball.ExtraType.ToLowerInvariant() switch
            {
                "wide" => (
                    "Wide",
                    @"^(Wide|Wide delivery|A wide delivery)[.!]?$"
                ),

                "no-ball" or "noball" => (
                    "No-ball",
                    @"^(No-ball|No-ball delivery|A no-ball delivery)[.!]?$"
                ),

                _ => (
                    "Illegal delivery",
                    @"^(Illegal delivery|An illegal delivery)[.!]?$"
                )
            };
        }

        return ball.Runs switch
        {
            0 => (
                "Dot ball",
                @"^(Dot ball|No run scored|A scoreless delivery)[.!]?$"
            ),

            1 => (
                "One run",
                @"^(One run|A single)( scored| taken| added)?[.!]?$"
            ),

            2 => (
                "Two runs",
                @"^Two runs( scored| taken| added)?[.!]?$"
            ),

            3 => (
                "Three runs",
                @"^Three runs( scored| taken| added)?[.!]?$"
            ),

            4 => (
                "Four runs",
                @"^(Four runs|A four)( scored| added)?[.!]?$"
            ),

            6 => (
                "Six runs",
                @"^(Six runs|A six)( scored| added)?[.!]?$"
            ),

            _ => ("", "")
        };
    }
}