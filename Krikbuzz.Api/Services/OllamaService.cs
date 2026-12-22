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
        CancellationToken cancellationToken = default)
    {
        var baseUrl = _configuration["Ollama:BaseUrl"]
            ?? "http://localhost:11434";

        var model = _configuration["Ollama:Model"]
            ?? "qwen2.5:1.5b";

        try
        {
            var body = new
            {
                model,
                prompt,
                stream = false,
                keep_alive = "10m",
                options = new
                {
                    temperature = 0,
                    num_predict = 5
                }
            };

            using var response = await Client.PostAsJsonAsync(
                $"{baseUrl.TrimEnd('/')}/api/generate",
                body,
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

            return result.GetString()?.Trim();
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Local AI unavailable: {ErrorType}",
                ex.GetType().Name);

            return null;
        }
    }
}