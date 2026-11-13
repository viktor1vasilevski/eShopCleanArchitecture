using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Auditing;

/// <summary>
/// Once a day (and once at start-up, e.g. after the free App Service plan slept), deletes audit entries past their
/// retention. Every instance may do it: deleting what is already gone deletes nothing. A failure is logged and the next
/// round tries again.
/// </summary>
internal sealed partial class AuditRetentionService(
    IServiceScopeFactory scopeFactory,
    IOptions<AuditTrailOptions> options,
    TimeProvider timeProvider,
    ILogger<AuditRetentionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        using var timer = new PeriodicTimer(settings.CleanupInterval, timeProvider);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var cutoff = timeProvider.GetUtcNow().UtcDateTime - settings.Retention;
                var deleted = await scope.ServiceProvider.GetRequiredService<AuditTrailCleanup>().DeleteOlderThanAsync(cutoff, stoppingToken);
                if (deleted > 0)
                    LogDeleted(deleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogFailed(ex);
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} audit entries past their retention.")]
    private partial void LogDeleted(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deleting old audit entries failed; trying again in the next round.")]
    private partial void LogFailed(Exception exception);
}
