using Gateway.Api.Services.Generation;

namespace Gateway.Api.Workers;

internal sealed class GenerationWatchdog(IServiceScopeFactory scopes, ILogger<GenerationWatchdog> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<FinalizationService>().SweepAsync(stoppingToken);
                await scope.ServiceProvider.GetRequiredService<IndexingService>().ExpireAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError("Generation deadline scan failed: {Type}", ex.GetType().Name);
            }
        }
    }
}
