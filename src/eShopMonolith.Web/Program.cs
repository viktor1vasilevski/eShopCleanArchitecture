using System.Globalization;
using System.Threading.RateLimiting;
using eShopMonolith.Application.Extensions;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Extensions;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Options;
using eShopMonolith.Web.Services;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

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
});

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>(name: "database", tags: ["ready"])
    .AddBlobStorageCheck(name: "blob-storage", tags: ["ready"]);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    // Local only: create/upgrade the database and seed roles + admin from User Secrets.
    // How other environments get their schema is decided in the Azure phase (Phase 8).
    await app.Services.MigrateAndSeedAsync(app.Lifetime.ApplicationStopping);
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Friendly page for 404 and other error status codes without a body (keeps the original status code).
app.UseStatusCodePagesWithReExecute("/Home/HttpStatus", "?code={0}");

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

app.MapControllerRoute(
        name: "areas",
        pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

await app.RunAsync();
