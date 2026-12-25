using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Krikbuzz.Api.Services;

public sealed class CloudflareAiService(
    IConfiguration configuration,
    ILogger<CloudflareAiService> logger)
{
    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    public async Task<string?> GenerateAsync(
        string prompt,
        CancellationToken ct = default)
    {
        var token = configuration["Cloudflare:ApiToken"];
        var accountId = configuration["Cloudflare:AccountId"];
        var model = configuration["Cloudflare:Model"]
            ?? "@cf/ibm-granite/granite-4.0-h-micro";

        if (string.IsNullOrWhiteSpace(token) ||
            string.IsNullOrWhiteSpace(accountId))
            return null;

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://api.cloudflare.com/client/v4/accounts/{accountId}/ai/run/{model}");

            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", token);

            request.Content = JsonContent.Create(new
            {
                messages = new[]
                {
                    new { role = "user", content = prompt }
                },
                max_tokens = 10,
                temperature = 0,
                stream = false
            });

            using var response = await Client.SendAsync(request, ct);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Cloudflare AI returned HTTP {StatusCode}",
                    (int)response.StatusCode);

                return null;
            }

            using var json = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(ct));

            var content = json.RootElement
                .GetProperty("result")
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();

            return content?.Trim().Trim('"').Trim();
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                "Cloudflare AI failed: {Type}",
                ex.GetType().Name);

            return null;
        }
    }
}