using System.Net;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Extensions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Testcontainers.Azurite;
using Testcontainers.MsSql;

namespace eShopMonolith.IntegrationTests.Infrastructure;

/// <summary>
/// Boots the real app against throw-away SQL Server and Azurite (blob storage) containers (Docker required).
/// Credentials are generated per run, so nothing secret lives in the repo.
/// </summary>
public sealed class EShopWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    // Blob storage emulator. --skipApiVersionCheck: the Azure SDK may speak a newer API version than the emulator knows.
    private readonly AzuriteContainer _azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:latest")
        .WithCommand("--skipApiVersionCheck")
        .Build();

    public string AdminEmail { get; } = "admin@test.local";
    public string AdminPassword { get; } = $"Aa1!{Guid.NewGuid():N}";

    /// <summary>The API key of the MCP endpoint (/mcp), generated per run. Valid calls run as the seeded admin.</summary>
    public string McpApiKey { get; } = $"{Guid.NewGuid():N}{Guid.NewGuid():N}";

    /// <summary>
    /// Every client talks https, like a browser in Azure: outside Development the cookies are <c>Secure</c>, and an
    /// HttpClient (like a browser) does not send a Secure cookie over plain http.
    /// </summary>
    public static readonly Uri BaseAddress = new("https://localhost");

    public EShopWebApplicationFactory() => ClientOptions.BaseAddress = BaseAddress;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" (not Development): Program.cs does not migrate; InitializeAsync does it explicitly.
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{InfrastructureServiceCollectionExtensions.ConnectionStringName}", BuildConnectionString());
        builder.UseSetting("Seed:Admin:Email", AdminEmail);
        builder.UseSetting("Seed:Admin:Password", AdminPassword);
        builder.UseSetting("BlobStorage:ConnectionString", _azurite.GetConnectionString());
        // All tests share one client IP; RateLimitingTests lowers these again for itself.
        builder.UseSetting("RateLimiting:AuthPermitLimit", "10000");
        builder.UseSetting("RateLimiting:ReviewPermitLimit", "10000");
        builder.UseSetting("RateLimiting:OrderPermitLimit", "10000");
        builder.UseSetting("RateLimiting:McpPermitLimit", "10000");
        builder.UseSetting("Mcp:ApiKey", McpApiKey);
        builder.UseSetting("Mcp:AdminUserEmail", AdminEmail);
        builder.UseSetting("Shop:PublicBaseUrl", BaseAddress.ToString()); // the links in account e-mails
        builder.UseSetting("Outbox:PollInterval", "00:00:00.200"); // tests should not wait 5 seconds per round
        // ExceptionHandlingTests checks the framework's own "request aborted" entry, which is logged at Debug.
        builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", "Debug");

        // Capture the e-mails instead of only logging them.
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);

            // Keep the log entries, so tests can check what was logged and how often.
            services.AddSingleton<ILoggerProvider>(Logs);

            // Test-only endpoints that throw on purpose (exception handling tests).
            services.AddControllersWithViews().AddApplicationPart(typeof(ThrowingTestController).Assembly);
        });
    }

    /// <summary>Every log entry the app wrote during the test run.</summary>
    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>Every e-mail the outbox processor sent during the test run.</summary>
    public CapturingEmailSender Emails { get; } = new();

    /// <summary>A client that does not follow redirects, so tests can assert on them.</summary>
    public HttpClient CreateClientWithoutRedirects() =>
        CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = BaseAddress });

    /// <summary>A client without auto-redirects, already logged in as the seeded admin.</summary>
    public async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = CreateClientWithoutRedirects();
        var login = await client.LoginAsync(AdminEmail, AdminPassword);
        if (login.StatusCode != HttpStatusCode.Redirect)
            throw new InvalidOperationException($"Admin login failed with status {login.StatusCode}.");

        return client;
    }

    /// <summary>Resolves a scoped service in its own scope, like a separate request would.</summary>
    public async Task<TResult> WithServiceAsync<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_sql.StartAsync(), _azurite.StartAsync());
        await Services.MigrateAndSeedAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _sql.DisposeAsync();
        await _azurite.DisposeAsync();
    }

    private string BuildConnectionString() => _sql.GetConnectionString() + ";Database=eShopMonolithTests";
}
