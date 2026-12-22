using System.Text.Json;
using Krikbuzz.Api.Models;

namespace Krikbuzz.Api.Services;

public sealed class AiCommentaryService(
    GeminiService gemini)
{
    public async Task<Dictionary<long, string>>
        GenerateBatchAsync(
            IReadOnlyList<Ball> balls,
            CancellationToken ct = default)
    {
        var facts = balls.Select(b => new
        {
            seq = b.Seq,
            innings = b.Innings,
            over = b.Over,
            ball = b.BallNumber,
            batter = b.Batter,
            bowler = b.Bowler,
            runs = b.Runs,
            extras = b.Extras,
            extraType = b.ExtraType,
            wicket = b.IsWicket,
            legal = b.IsLegal,
            totalRuns = b.TotalRuns,
            totalWickets = b.TotalWickets
        });

        var prompt = $$"""
            Generate one cricket commentary sentence
            for each supplied delivery.

            Use only the supplied facts.
            Maximum 20 words per commentary.
            Never invent statistics, players,
            shot directions or crowd reactions.

            Return ONLY a valid JSON array.

            Example:
            [{"seq":1,"commentary":"Four runs added to the score."}]

            Return every supplied sequence exactly once.

            Deliveries:
            {{JsonSerializer.Serialize(facts)}}
            """;

        var result = await gemini.GenerateAsync(
            prompt, ct);

        var output = new Dictionary<long, string>();

        if (string.IsNullOrWhiteSpace(result))
            return output;

        result = result.Trim();

        if (result.StartsWith("```"))
        {
            var firstLine = result.IndexOf('\n');
            var lastFence = result.LastIndexOf("```");

            if (firstLine >= 0 && lastFence > firstLine)
            {
                result = result[
                    (firstLine + 1)..lastFence].Trim();
            }
        }

        var validSequences = balls
            .Select(b => b.Seq)
            .ToHashSet();

        try
        {
            using var json = JsonDocument.Parse(result);

            if (json.RootElement.ValueKind
                != JsonValueKind.Array)
                return output;

            foreach (var item in
                json.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty(
                    "seq", out var seqElement))
                    continue;

                if (!seqElement.TryGetInt64(
                    out var seq))
                    continue;

                if (!validSequences.Contains(seq))
                    continue;

                if (!item.TryGetProperty(
                    "commentary", out var textElement))
                    continue;

                if (textElement.ValueKind
                    != JsonValueKind.String)
                    continue;

                var text = textElement.GetString()?.Trim();

                if (string.IsNullOrWhiteSpace(text) ||
                    text.Length > 300)
                    continue;

                output.TryAdd(seq, text);
            }
        }
        catch (JsonException)
        {
            output.Clear();
        }

        return output;
    }
}
