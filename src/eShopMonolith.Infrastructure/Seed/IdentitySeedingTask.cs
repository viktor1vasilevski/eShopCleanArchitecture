using eShopMonolith.Infrastructure.Background;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.Infrastructure.Seed;

/// <summary>
/// Seeds the roles and the first admin (<see cref="IdentitySeeder"/>) once per process, in the first sweep – i.e. the
/// first time somebody else has woken the database (Phase 18). Start-up no longer waits for it, and a cold start no
/// longer wakes the database by itself. After a deployment the smoke test (<c>/health/ready</c>) opens a connection,
/// so a new admin exists seconds after the deploy. A failure is logged and tried again in the next sweep.
/// <para>Registered only where the host asks for it (Production): Development seeds at start, tests seed themselves.</para>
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
