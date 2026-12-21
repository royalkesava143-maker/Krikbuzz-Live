
namespace Krikbuzz.Api.Services;

public sealed class MatchSimulator(
    MatchEngine engine,
    ILogger<MatchSimulator> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "Krikbuzz live simulator started.");

        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(2));

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await engine.GenerateBallAsync(
                        "demo",
                        stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(
                        ex,
                        "Failed to generate demo ball.");
                }

                if (!await timer.WaitForNextTickAsync(
                    stoppingToken))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
        }

        logger.LogInformation(
            "Krikbuzz live simulator stopped.");
    }
}
