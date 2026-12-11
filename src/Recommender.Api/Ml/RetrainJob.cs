namespace Recommender.Api.Ml;

/// <summary>
/// New ratings arrive all the time, so the model gets old. This job trains a fresh one on a timer.
/// </summary>
public class RetrainJob(RecommendationService recommendations, IConfiguration config, ILogger<RetrainJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = config.GetValue("Retrain:IntervalMinutes", 60);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var model = recommendations.Retrain();
                logger.LogInformation("Model retrained on {Count} ratings. Test error {Error:F3}.", model.RatingCount, model.TestError);
            }
            catch (Exception ex)
            {
                // Keep serving the old model. A failed retrain must never take recommendations down.
                logger.LogError(ex, "Retrain failed. The previous model stays in use.");
            }
        }
    }
}
