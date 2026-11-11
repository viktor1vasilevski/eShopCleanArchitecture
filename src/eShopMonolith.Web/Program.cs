using System.Globalization;
using System.Threading.RateLimiting;
using Azure.Identity;
using eShopMonolith.Application.Extensions;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Extensions;
using eShopMonolith.Web.ErrorHandling;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Mcp;
using eShopMonolith.Web.Observability;
using eShopMonolith.Web.Options;
using eShopMonolith.Web.Security;
using eShopMonolith.Web.Services;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// Key Vault only when KeyVault:Uri is set (in Azure, as an App Service setting). Locally it is absent, so User
// Secrets keep working. Secret names use "--" for ":" (Seed--Admin--Password -> Seed:Admin:Password).
var keyVaultUri = builder.Configuration["KeyVault:Uri"];
if (!string.IsNullOrWhiteSpace(keyVaultUri))
{
    // DefaultAzureCredential: the managed identity in App Service (AZURE_CLIENT_ID picks it), `az login` locally.
    builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());
}

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration);

builder.Services.AddOptions<ShopOptions>()
    .Bind(builder.Configuration.GetSection(ShopOptions.SectionName))
    .Validate(o => TimeZoneInfo.TryFindSystemTimeZoneById(o.TimeZone, out _), $"{ShopOptions.SectionName}:TimeZone is not a known time zone.")
    .ValidateOnStart();
builder.Services.AddSingleton<ShopTime>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
});

// Traces, metrics and logs (OpenTelemetry). Exported only where configured: Application Insights in Azure, OTLP locally.
builder.Services.AddObservability(builder.Configuration);

// Unhandled exceptions: classified, logged once and shown as an error page (Testing and Production; Development
// keeps the developer exception page).
builder.Services.AddErrorHandling();

builder.Services.AddControllersWithViews(options =>
{
    // Every unsafe HTTP method (POST, PUT, DELETE...) must carry a valid anti-forgery token.
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

// Slows down password guessing, mass registration and review spam. Limits are per minute.
var rateLimits = builder.Configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>() ?? new RateLimitingOptions();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Per client IP: the visitor is not signed in yet.
    options.AddPolicy(RateLimitPolicies.Auth, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = rateLimits.AuthPermitLimit, Window = TimeSpan.FromMinutes(1) }));

    // Per customer: the user id is known (these actions require sign-in).
    options.AddPolicy(RateLimitPolicies.Reviews, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.GetUserId() ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = rateLimits.ReviewPermitLimit, Window = TimeSpan.FromMinutes(1) }));

    options.AddPolicy(RateLimitPolicies.Orders, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.GetUserId() ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = rateLimits.OrderPermitLimit, Window = TimeSpan.FromMinutes(1) }));

    // The MCP endpoint, per client IP. Runs after authorization, so it limits calls that carry the right API key.
    options.AddPolicy(RateLimitPolicies.Mcp, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = rateLimits.McpPermitLimit, Window = TimeSpan.FromMinutes(1) }));
});

// The admin use cases as tools for an AI assistant (MCP, /mcp) – only when Mcp:ApiKey is configured.
builder.Services.AddShopMcp(builder.Configuration);

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>(name: "database", tags: ["ready"])
    .AddBlobStorageCheck(name: "blob-storage", tags: ["ready"]);

// No "Server: Kestrel" header: it tells an attacker nothing useful to us, but saves them a lookup.
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

var app = builder.Build();

// First in the pipeline, so every response – also static files and error pages – carries the browser protections.
app.UseSecurityHeaders(app.Environment.IsDevelopment());

if (app.Environment.IsDevelopment())
{
    // Local only: create/upgrade the database and seed roles + admin from User Secrets.
    await app.Services.MigrateAndSeedAsync(app.Lifetime.ApplicationStopping);
}
else
{
    if (app.Environment.IsProduction())
    {
        // Azure: the schema comes from the pipeline's migration bundle, never from startup. Seeding is idempotent,
        // so it runs on every start (admin from Key Vault). A failure is logged instead of crashing the app, so
        // /health and the logs stay reachable. ("Testing" skips this: the tests migrate and seed themselves.)
        try
        {
            await app.Services.SeedIdentityAsync(app.Lifetime.ApplicationStopping);
        }
        catch (Exception ex)
        {
            ProgramLog.SeedingFailed(app.Logger, ex);
        }
    }

    app.UseErrorHandling();
    app.UseHsts();
}

// Friendly page for 404 and other error status codes without a body (keeps the original status code).
app.UseStatusCodePagesWithReExecute("/Home/HttpStatus", "?code={0}");

// /mcp answers a program, not a person: bare status codes instead of the HTML status page; 404 when not configured.
app.UseShopMcp();

app.UseHttpsRedirection();

// One fixed culture for parsing and formatting, so "999.99" means the same on every machine and server.
var shopCulture = new CultureInfo("en-US");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(shopCulture),
    SupportedCultures = [shopCulture],
    SupportedUICultures = [shopCulture],
});

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();

// Liveness: is the process up? No database call.
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
// Readiness: can the app reach its database and blob storage?
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

// Remote MCP server: API key + rate limit. Not mapped (404) when Mcp:ApiKey is not configured.
app.MapShopMcp();

app.MapControllerRoute(
        name: "areas",
        pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

await app.RunAsync();

/// <summary>Log messages of the startup code (source-generated, like every other log message in the app).</summary>
internal static partial class ProgramLog
{
    [LoggerMessage(Level = LogLevel.Critical, Message = "Identity seeding failed. Have the migrations been applied?")]
    public static partial void SeedingFailed(ILogger logger, Exception exception);
}
