using System.Net.Http.Json;
using System.Text.Json;

namespace Krikbuzz.Api.Services;

public sealed class GeminiService(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<GeminiService> logger)
{
    public async Task<string?> GenerateAsync(
        string prompt,
        CancellationToken ct = default)
    {
        var apiKey = configuration["Gemini:ApiKey"];

        var model = configuration["Gemini:Model"]
            ?? "gemini-3.5-flash-lite";

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogWarning(
                "Gemini API key is not configured.");

            return null;
        }

        var body = new
        {
            contents = new[]
            {
                new
                {
                    parts = new[]
                    {
                        new { text = prompt }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.2,
                maxOutputTokens = 512
            }
        };

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent");

            request.Headers.Add(
                "x-goog-api-key", apiKey);

            request.Content = JsonContent.Create(body);

            using var response = await httpClient
                .SendAsync(request, ct);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Gemini request failed with HTTP {StatusCode}.",
                    (int)response.StatusCode);

                return null;
            }

            using var json = JsonDocument.Parse(
                await response.Content
                    .ReadAsStringAsync(ct));

            if (!json.RootElement.TryGetProperty(
                "candidates", out var candidates) ||
                candidates.GetArrayLength() == 0)
            {
                return null;
            }

            var candidate = candidates[0];

            if (!candidate.TryGetProperty(
                "content", out var content) ||
                !content.TryGetProperty(
                    "parts", out var parts))
            {
                return null;
            }

            var texts = new List<string>();

            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty(
                    "thought", out var thought) &&
                    thought.ValueKind == JsonValueKind.True)
                {
                    continue;
                }

                if (part.TryGetProperty(
                    "text", out var text))
                {
                    var value = text.GetString();

                    if (!string.IsNullOrWhiteSpace(value))
                        texts.Add(value);
                }
            }

            var result = string.Join(" ", texts).Trim();

            return string.IsNullOrWhiteSpace(result)
                ? null
                : result;
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                "Gemini request failed: {ErrorType}",
                ex.GetType().Name);

            return null;
        }
    }
}