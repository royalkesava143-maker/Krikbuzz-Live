using System.Text.RegularExpressions;
using Krikbuzz.Api.Models;

namespace Krikbuzz.Api.Services;

public sealed class AiCommentaryService
{
    private readonly OllamaService _ollama;
    private readonly CloudflareAiService _cloudflare;
    private readonly bool _useCloud;

    public AiCommentaryService(
        IConfiguration configuration,
        ILogger<OllamaService> logger,
        ILogger<CloudflareAiService> cloudLogger)
    {
        _ollama = new OllamaService(configuration, logger);
        _cloudflare = new CloudflareAiService(
            configuration, cloudLogger);

        _useCloud = configuration.GetValue(
            "Cloudflare:Enabled", false);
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
                results[ball.Seq] = commentary;
        }

        return results;
    }

    private async Task<string?> GenerateAsync(
        Ball ball,
        CancellationToken ct)
    {
        var (fact, pattern) = GetDeliveryRules(ball);

        if (string.IsNullOrWhiteSpace(pattern))
            return null;

        string? generated;

        if (_useCloud)
        {
            generated = await _cloudflare.GenerateAsync(
                $"Cricket: {fact}. Rephrase in 2-4 words. No extra facts.",
                ct);
        }
        else
        {
            generated = await _ollama.GenerateAsync(
                $"Write a short cricket commentary for: {fact}. Return JSON.",
                pattern,
                ct);
        }

        if (string.IsNullOrWhiteSpace(generated))
            return null;

        generated = generated.Trim().Trim('"').Trim();

        if (generated.Length > 100 ||
            generated.Contains('\n') ||
            generated.Contains('\r'))
            return null;

        if (!Regex.IsMatch(
            generated,
            pattern,
            RegexOptions.IgnoreCase |
            RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(100)))
            return null;

        var sentence = generated.TrimEnd('.', '!');

        // Expand short, validated AI responses using stored facts.
        if (sentence.Equals("Run scored",
                StringComparison.OrdinalIgnoreCase))
            sentence = "One run scored";

        if (sentence.Equals("Six",
                StringComparison.OrdinalIgnoreCase))
            sentence = "Six runs scored";

        if (sentence.Equals("Illegal delivery",
                StringComparison.OrdinalIgnoreCase) &&
            !ball.IsLegal)
            sentence = fact;

        if (ball.Extras > 0)
        {
            var unit = ball.Extras == 1
                ? "extra" : "extras";

            sentence += $". {ball.Extras} {unit}";
        }

        return $"{sentence}. Score: " +
               $"{ball.TotalRuns}/{ball.TotalWickets}.";
    }

    private static (string Fact, string Pattern)
        GetDeliveryRules(Ball ball)
    {
        if (ball.IsWicket)
            return (
                "Wicket",
                @"^(Wicket|A wicket falls|The batter is dismissed|Dismissal)[.!]?$"
            );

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
                    @"^(No-ball|No ball|No-ball delivery|A no-ball delivery|Illegal delivery)[.!]?$"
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
                @"^(Dot ball|No run|No run scored|A scoreless delivery)[.!]?$"
            ),

            1 => (
                "One run",
                @"^((One run|A single)( scored| taken| added)?|Run scored)[.!]?$"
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
                @"^(Six|Six runs|A six)( scored| added)?[.!]?$"
            ),

            _ => ("", "")
        };
    }
}