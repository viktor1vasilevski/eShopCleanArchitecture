using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Background;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Messaging;

/// <summary>
/// Deletes finished outbox messages past their retention, at most once per <see cref="OutboxOptions.RetentionInterval"/>.
/// A sweep task: it runs while the database is awake anyway. Every instance may do it; deleting what is already gone
/// deletes nothing.
/// </summary>
internal sealed class OutboxRetentionTask(IServiceScopeFactory scopeFactory, IOptions<OutboxOptions> options) : ISweepTask
{
    private DateTime _lastRunUtc = DateTime.MinValue;

    public string Name => "outbox retention";

    public async Task RunIfDueAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (utcNow - _lastRunUtc < settings.RetentionInterval)
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IOutboxProcessor>()
            .DeleteFinishedAsync(settings.SentRetention, settings.FailedRetention, cancellationToken);
        _lastRunUtc = utcNow;
    }
}
