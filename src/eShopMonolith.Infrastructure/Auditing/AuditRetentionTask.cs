using eShopMonolith.Infrastructure.Background;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Auditing;

/// <summary>
/// At most once per <see cref="AuditTrailOptions.CleanupInterval"/>. Every instance may do it: deleting what is gone
/// deletes nothing.
/// </summary>
internal sealed partial class AuditRetentionTask(
    IServiceScopeFactory scopeFactory,
    IOptions<AuditTrailOptions> options,
    ILogger<AuditRetentionTask> logger) : ISweepTask
{
    private DateTime _lastRunUtc = DateTime.MinValue;

    public string Name => "audit retention";

    public async Task RunIfDueAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (utcNow - _lastRunUtc < settings.CleanupInterval)
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        var deleted = await scope.ServiceProvider.GetRequiredService<AuditTrailCleanup>()
            .DeleteOlderThanAsync(utcNow - settings.Retention, cancellationToken);
        if (deleted > 0)
            LogDeleted(deleted);

        _lastRunUtc = utcNow;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} audit entries past their retention.")]
    private partial void LogDeleted(int count);
}
