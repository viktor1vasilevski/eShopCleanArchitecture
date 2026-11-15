using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.Infrastructure.Extensions;

public static class DatabaseInitializerExtensions
{
    /// <summary>
    /// Local development (and tests): applies pending migrations, then seeds roles and the admin user.
    /// One context, so one migration set.
    /// </summary>
    public static async Task MigrateAndSeedAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync(cancellationToken);
        }

        await services.SeedIdentityAsync(cancellationToken);
    }

    /// <summary>
    /// Seeds roles, the admin user and the MCP's OAuth clients (Phase 22) without touching the schema. Idempotent.
    /// </summary>
    public static async Task SeedIdentityAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        await SeedAsync(scope.ServiceProvider, cancellationToken);
    }

    /// <summary>Everything that is seeded, in one scope – start-up (Development, tests) and the background work (Production).</summary>
    internal static async Task SeedAsync(IServiceProvider scopedServices, CancellationToken cancellationToken)
    {
        await scopedServices.GetRequiredService<IdentitySeeder>().SeedAsync(cancellationToken);
        await scopedServices.GetRequiredService<OAuthClientSeeder>().SeedAsync(cancellationToken);
    }
}
