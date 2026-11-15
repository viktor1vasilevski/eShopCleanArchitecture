using eShopMonolith.Application.Extensions;
using eShopMonolith.Infrastructure.Extensions;
using eShopMonolith.Web.ErrorHandling;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Mcp;
using eShopMonolith.Web.Observability;
using eShopMonolith.Web.Security;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddKeyVaultIfConfigured();

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    // Production seeds in the background work, not at start-up (Phase 18).
    .AddDatabaseStartup(builder.Environment);

// The actor of every audit entry: the request's user (after AddInfrastructure, whose default is "the system").
builder.Services.AddCurrentUser();

builder.Services.AddShopTime(builder.Configuration);
builder.Services.AddAccountLinks();
builder.Services.AddShopCookies(builder.Environment.IsDevelopment());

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

builder.Services.AddShopRateLimiting(builder.Configuration);

// The admin use cases as tools for an AI assistant (MCP, /mcp) – only when Mcp:ApiKey is configured.
builder.Services.AddShopMcp(builder.Configuration, builder.Environment);

builder.Services.AddShopHealthChecks(builder.Configuration);

// No "Server: Kestrel" header: it tells an attacker nothing useful to us, but saves them a lookup.
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

var app = builder.Build();

// Development migrates and seeds; Production and Testing do nothing here – a cold start must not wake the database.
await app.PrepareDatabaseAsync();

// The order of the middleware below matters: each one only sees what the ones before it let through.

// First in the pipeline, so every response – also static files and error pages – carries the browser protections.
app.UseSecurityHeaders(app.Environment.IsDevelopment());

if (!app.Environment.IsDevelopment())
{
    app.UseErrorHandling();
    app.UseHsts();
}

// Friendly page for 404 and other error status codes without a body (keeps the original status code).
app.UseStatusCodePagesWithReExecute("/Home/HttpStatus", "?code={0}");

// /mcp answers a program, not a person: bare status codes instead of the HTML status page; 404 when not configured.
app.UseShopMcp();

app.UseHttpsRedirection();
app.UseShopCulture();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
// After authorization, so the per-customer limits know the user id.
app.UseRateLimiter();

app.MapStaticAssets();
app.MapShopHealthChecks();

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
