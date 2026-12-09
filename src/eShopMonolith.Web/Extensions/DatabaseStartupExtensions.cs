using eShopMonolith.Infrastructure.Extensions;

namespace eShopMonolith.Web.Extensions;

public static class DatabaseStartupExtensions
{
    /// <summary>
    /// <b>Production</b> seeds in the background work's first sweep: a cold start must not wake the serverless database.
    /// </summary>
    public static IServiceCollection AddDatabaseStartup(this IServiceCollection services, IHostEnvironment environment)
    {
        if (environment.IsProduction())
            services.AddIdentitySeedingInBackground();

        return services;
    }

    /// <summary>
    /// <b>Development</b> migrates and seeds. <b>Production</b>: nothing (the pipeline migrates, the background work
    /// seeds). <b>Testing</b>: nothing (the tests do it).
    /// </summary>
    public static async Task PrepareDatabaseAsync(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
            await app.Services.MigrateAndSeedAsync(app.Lifetime.ApplicationStopping);
    }
}
