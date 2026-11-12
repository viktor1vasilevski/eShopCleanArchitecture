using eShopMonolith.Infrastructure.Extensions;

namespace eShopMonolith.Web.Extensions;

/// <summary>What happens to the database when the app starts – it depends on the environment.</summary>
public static partial class DatabaseStartupExtensions
{
    /// <summary>
    /// <list type="bullet">
    /// <item><b>Development</b>: create/upgrade the database and seed roles + admin from User Secrets.</item>
    /// <item><b>Production</b> (Azure): the schema comes from the pipeline's migration bundle, never from startup.
    /// Seeding is idempotent, so it runs on every start (admin from Key Vault). A failure is logged instead of crashing
    /// the app, so <c>/health</c> and the logs stay reachable.</item>
    /// <item><b>Testing</b>: nothing – the tests migrate and seed themselves.</item>
    /// </list>
    /// </summary>
    public static async Task PrepareDatabaseAsync(this WebApplication app)
    {
        var stopping = app.Lifetime.ApplicationStopping;

        if (app.Environment.IsDevelopment())
        {
            await app.Services.MigrateAndSeedAsync(stopping);
        }
        else if (app.Environment.IsProduction())
        {
            try
            {
                await app.Services.SeedIdentityAsync(stopping);
            }
            catch (Exception ex)
            {
                LogSeedingFailed(app.Logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "Identity seeding failed. Have the migrations been applied?")]
    private static partial void LogSeedingFailed(ILogger logger, Exception exception);
}
