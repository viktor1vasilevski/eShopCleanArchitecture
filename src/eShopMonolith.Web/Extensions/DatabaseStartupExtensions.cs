using eShopMonolith.Infrastructure.Extensions;

namespace eShopMonolith.Web.Extensions;

/// <summary>What happens to the database when the app starts – it depends on the environment.</summary>
public static class DatabaseStartupExtensions
{
    /// <summary>
    /// <b>Production</b> (Azure): the roles and the first admin (from Key Vault) are seeded by the background work, in its
    /// first sweep – once something else has woken the database (Phase 18). Start-up never touches the database there:
    /// on the free App Service plan every cold start would otherwise wake the serverless database. A failure is logged
    /// and tried again in the next sweep.
    /// </summary>
    public static IServiceCollection AddDatabaseStartup(this IServiceCollection services, IHostEnvironment environment)
    {
        if (environment.IsProduction())
            services.AddIdentitySeedingInBackground();

        return services;
    }

    /// <summary>
    /// <list type="bullet">
    /// <item><b>Development</b>: create/upgrade the database and seed roles + admin from User Secrets.</item>
    /// <item><b>Production</b> (Azure): nothing. The schema comes from the pipeline's migration bundle, the seeding from
    /// the background work (<see cref="AddDatabaseStartup"/>).</item>
    /// <item><b>Testing</b>: nothing – the tests migrate and seed themselves.</item>
    /// </list>
    /// </summary>
    public static async Task PrepareDatabaseAsync(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
            await app.Services.MigrateAndSeedAsync(app.Lifetime.ApplicationStopping);
    }
}
