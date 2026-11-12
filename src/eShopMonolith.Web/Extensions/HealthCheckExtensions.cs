using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Extensions;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace eShopMonolith.Web.Extensions;

/// <summary>
/// Two endpoints with two questions. Liveness (<c>/health</c>): is the process up? Readiness (<c>/health/ready</c>):
/// can the app reach its database and blob storage? Only the checks tagged <see cref="ReadyTag"/> run for readiness.
/// </summary>
public static class HealthCheckExtensions
{
    private const string ReadyTag = "ready";

    public static IServiceCollection AddShopHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>(name: "database", tags: [ReadyTag])
            .AddBlobStorageCheck(name: "blob-storage", tags: [ReadyTag]);
        return services;
    }

    public static IEndpointRouteBuilder MapShopHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        // Liveness: no check runs, so no database call.
        endpoints.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag) });
        return endpoints;
    }
}
