using eShopMonolith.Infrastructure.Background;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.Infrastructure.Seed;

/// <summary>
/// Seeds once per process in the first sweep, so a cold start does not wake the database. After a deployment the
/// smoke test wakes it, so a new admin exists seconds later. Production only.
/// </summary>
internal sealed class IdentitySeedingTask(IServiceScopeFactory scopeFactory) : ISweepTask
{
    private bool _done;

    public string Name => "identity seeding";

    public async Task RunIfDueAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        if (_done)
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        await Extensions.DatabaseInitializerExtensions.SeedAsync(scope.ServiceProvider, cancellationToken);
        _done = true;
    }
}
