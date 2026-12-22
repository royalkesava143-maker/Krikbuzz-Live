using System.Net.Http.Json;
using System.Text.Json;

namespace Krikbuzz.Api.Services;

public sealed class OllamaService
{
    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    private readonly IConfiguration _configuration;
    private readonly ILogger<OllamaService> _logger;

    public OllamaService(
        IConfiguration configuration,
        ILogger<OllamaService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<string?> GenerateAsync(
        string prompt,
        string pattern,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = (
            _configuration["Ollama:BaseUrl"]
            ?? "http://localhost:11434"
        ).TrimEnd('/');

        var model =
            _configuration["Ollama:Model"]
            ?? "qwen2.5:1.5b";

        try
        {
            var request = new
            {
                model,
                prompt,
                stream = false,
                keep_alive = "10m",

                format = new
                {
                    type = "object",

                    properties = new
                    {
                        commentary = new
                        {
                            type = "string",
                            pattern
                        }
                    },

                    required = new[] { "commentary" },
                    additionalProperties = false
                },

                options = new
                {
                    temperature = 0.0,
                    num_predict = 40,
                    num_ctx = 1024
                }
            };

            using var response = await Client.PostAsJsonAsync(
                $"{baseUrl}/api/generate",
                request,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Ollama returned HTTP {StatusCode}",
                    (int)response.StatusCode);

                return null;
            }

            using var document = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(
                    cancellationToken));

            if (!document.RootElement.TryGetProperty(
                    "response", out var result))
            {
                return null;
            }

            var raw = result.GetString();

            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            using var generated = JsonDocument.Parse(raw);

            if (!generated.RootElement.TryGetProperty(
                    "commentary", out var commentary))
            {
                return null;
            }

            var text = commentary.GetString()?.Trim();

            return string.IsNullOrWhiteSpace(text)
                ? null
                : text;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "Local AI generation failed: {ErrorType}",
                exception.GetType().Name);

            return null;
        }
    }
}