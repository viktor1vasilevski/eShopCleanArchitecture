using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Extensions;
using eShopMonolith.Web.Options;
using eShopMonolith.Web.Security;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Web.Extensions;

/// <summary>
/// Liveness (<c>/health</c>) is open and touches nothing. Readiness (<c>/health/ready</c>) opens a database connection,
/// so in Azure it answers only a caller with the key – anybody else gets a 404 and the database is not woken.
/// </summary>
public static class HealthCheckExtensions
{
    private const string ReadyTag = "ready";

    public static IServiceCollection AddShopHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ReadinessOptions>().Bind(configuration.GetSection(ReadinessOptions.SectionName));

        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>(name: "database", tags: [ReadyTag])
            .AddBlobStorageCheck(name: "blob-storage", tags: [ReadyTag]);
        return services;
    }

    public static IEndpointRouteBuilder MapShopHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        // Liveness: no check runs, so no database call.
        endpoints.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });

        var readiness = endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag) });
        var key = endpoints.ServiceProvider.GetRequiredService<IOptions<ReadinessOptions>>().Value.ReadyKey?.Trim();
        if (!string.IsNullOrEmpty(key))
            readiness.Add(endpoint => endpoint.RequestDelegate = RequireKey(key, endpoint.RequestDelegate!));

        return endpoints;
    }

    private static RequestDelegate RequireKey(string key, RequestDelegate checks) => context =>
    {
        string? presented = context.Request.Headers[ReadinessOptions.KeyHeader];
        if (!string.IsNullOrWhiteSpace(presented) && SecretComparer.Matches(presented.Trim(), key))
            return checks(context);

        // A probe answers a program: no HTML status page. And "not found" tells a scanner nothing.
        if (context.Features.Get<IStatusCodePagesFeature>() is { } statusCodePages)
            statusCodePages.Enabled = false;
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return Task.CompletedTask;
    };
}
