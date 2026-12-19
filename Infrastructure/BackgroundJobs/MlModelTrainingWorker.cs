using Aligno.Infrastructure.Ml;

namespace Aligno.Infrastructure.BackgroundJobs;

/// <summary>
/// Non-blocking startup &amp; periodic retraining worker for all 5 ML.NET models.
/// Delays initial training by 3 seconds so Render health check (/api/v1/health) responds immediately.
/// </summary>
public class MlModelTrainingWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MlModelRegistry _registry;
    private readonly ILogger<MlModelTrainingWorker> _logger;

    public MlModelTrainingWorker(
        IServiceScopeFactory scopeFactory,
        MlModelRegistry registry,
        ILogger<MlModelTrainingWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _registry = registry;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Short initial delay so Kestrel opens port & passes health check before training starts
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var isFirstRun = true;
        while (!stoppingToken.IsCancellationRequested)
        {
            if (_registry.IsEnabled)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var predictionService = scope.ServiceProvider.GetRequiredService<MlPredictionService>();
                    var trigger = isFirstRun ? "AutoStartup" : "ScheduledPeriodic";
                    await predictionService.TriggerRetrainAsync(actorId: null, triggerSource: trigger, ct: stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Error while running ML.NET background training cycle.");
                }
            }

            isFirstRun = false;

            var delayHours = Math.Clamp(_registry.AutoRetrainIntervalHours, 1, 168);
            try
            {
                await Task.Delay(TimeSpan.FromHours(delayHours), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
