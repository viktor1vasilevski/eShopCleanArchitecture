using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Background;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Messaging;

/// <summary>
/// At most once per <see cref="OutboxOptions.RetentionInterval"/>. Every instance may do it: deleting what is gone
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
