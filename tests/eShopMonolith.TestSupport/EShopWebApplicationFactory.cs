using System.Globalization;
using System.Net;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Extensions;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.Infrastructure.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Testcontainers.Azurite;
using Testcontainers.MsSql;

namespace eShopMonolith.TestSupport;

/// <summary>
/// Boots the real app against throw-away SQL Server and Azurite (blob storage) containers (Docker required).
/// Credentials are generated per run, so nothing secret lives in the repo.
/// </summary>
public sealed class EShopWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // 2025: the first SQL Server with the vector type (search by meaning). Azure SQL has it too.
    private const string SqlImage = "mcr.microsoft.com/mssql/server:2025-latest";

    private MsSqlContainer? _sql;

    // Blob storage emulator. --skipApiVersionCheck: the Azure SDK may speak a newer API version than the emulator knows.
    private readonly AzuriteContainer _azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:latest")
        .WithCommand("--skipApiVersionCheck")
        .Build();

    public string AdminEmail { get; } = "admin@test.local";
    public string AdminPassword { get; } = $"Aa1!{Guid.NewGuid():N}";

    /// <summary>
    /// Every client talks https, like a browser in Azure: outside Development the cookies are <c>Secure</c>, and an
    /// HttpClient (like a browser) does not send a Secure cookie over plain http.
    /// </summary>
    public static readonly Uri BaseAddress = new("https://localhost");

    public EShopWebApplicationFactory() => ClientOptions.BaseAddress = BaseAddress;

    /// <summary>The background work's intervals in the tests (minutes in production).</summary>
    public static readonly TimeSpan BackgroundCheckInterval = TimeSpan.FromMilliseconds(100);
    public static readonly TimeSpan BackgroundSweepInterval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan BackgroundActivityWindow = TimeSpan.FromSeconds(1);

    /// <summary>The test database, for tests that must write past EF Core (e.g. a message "another instance" wrote).</summary>
    public string ConnectionString => BuildConnectionString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" (not Development): Program.cs does not migrate; InitializeAsync does it explicitly.
        builder.UseEnvironment("Testing");
        // The static files of a build (not a publish) are spread over wwwroot and obj/ (the compressed .gz copies); only
        // Development reads the manifest that maps them by itself. Without it a browser that accepts gzip (every browser)
        // gets an empty CSS or JS file – found by the browser tests; HttpClient never asks for gzip.
        builder.UseStaticWebAssets();
        builder.UseSetting($"ConnectionStrings:{InfrastructureServiceCollectionExtensions.ConnectionStringName}", BuildConnectionString());
        builder.UseSetting("Seed:Admin:Email", AdminEmail);
        builder.UseSetting("Seed:Admin:Password", AdminPassword);
        builder.UseSetting("BlobStorage:ConnectionString", _azurite.GetConnectionString());
        // All tests share one client IP; RateLimitingTests lowers these again for itself.
        builder.UseSetting("RateLimiting:AuthPermitLimit", "10000");
        builder.UseSetting("RateLimiting:ReviewPermitLimit", "10000");
        builder.UseSetting("RateLimiting:OrderPermitLimit", "10000");
        builder.UseSetting("RateLimiting:McpPermitLimit", "10000");
        builder.UseSetting("RateLimiting:WebhookPermitLimit", "10000");
        builder.UseSetting("RateLimiting:AssistantPermitLimit", "10000");
        builder.UseSetting("RateLimiting:SearchPermitLimit", "10000");
        // Low, so AssistantTests reaches it quickly; every test uses a customer of its own.
        builder.UseSetting("ShoppingAssistant:DailyMessageLimit", AssistantDailyMessageLimit.ToString(CultureInfo.InvariantCulture));
        // The MCP endpoint and its OAuth server; a call needs a token from the admin's consent (McpOAuthFlow).
        builder.UseSetting("Mcp:Enabled", "true");
        builder.UseSetting("Shop:PublicBaseUrl", BaseAddress.ToString()); // the links in account e-mails
        // Tests cannot wait minutes for a sweep (BackgroundWorkTests relies on these values).
        builder.UseSetting("BackgroundWork:CheckInterval", BackgroundCheckInterval.ToString("c", CultureInfo.InvariantCulture));
        builder.UseSetting("BackgroundWork:SweepInterval", BackgroundSweepInterval.ToString("c", CultureInfo.InvariantCulture));
        builder.UseSetting("BackgroundWork:ActivityWindow", BackgroundActivityWindow.ToString("c", CultureInfo.InvariantCulture));
        builder.UseSetting("BackgroundWork:FailureRetryDelay", "00:00:01");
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

            // Product image downloads reach the fake host, never the internet.
            services.AddHttpClient(ProductImageDownloadOptions.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(ImageHost.CreateHandler);

            // Search by meaning is on in every test, through real SQL, with a model that needs no network.
            services.RemoveAll<ITextEmbedder>();
            services.AddSingleton<ITextEmbedder>(Embedder);

            // The shopping assistant is on in every test, with a model that needs no network.
            services.RemoveAll<IAssistantModel>();
            services.AddSingleton<IAssistantModel>(Assistant);

            // Online payment is on in every test, with a bank that needs no network.
            services.RemoveAll<IPaymentGateway>();
            services.AddSingleton<IPaymentGateway>(Bank);
            // The payment tests decide themselves when the background work comes along; one test puts it back.
            services.Remove(services.Single(d => d.ImplementationType?.Name == "PaymentSweepTask"));

            // Breaks the database only for the test that asks for it (FailurePathTests).
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(DatabaseFaults));
            // The same over the network, for one request (ShopPausedTests).
            services.AddSingleton<IStartupFilter>(new DatabaseRefusal(DatabaseFaults));
        });
    }

    /// <summary>Lets a test break the database at a chosen moment.</summary>
    public DatabaseFaults DatabaseFaults { get; } = new();

    /// <summary>The embedding model of the test run.</summary>
    public FakeTextEmbedder Embedder { get; } = new();

    /// <summary>The chat model of the test run.</summary>
    public FakeAssistantModel Assistant { get; } = new();

    /// <summary>The payment provider of the test run.</summary>
    public FakePaymentGateway Bank { get; } = new();

    public const int AssistantDailyMessageLimit = 5;

    /// <summary>What the product image downloader finds "on the internet".</summary>
    public FakeImageHost ImageHost { get; } = new();

    /// <summary>Every log entry the app wrote during the test run.</summary>
    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>Every e-mail the outbox processor sent during the test run.</summary>
    public CapturingEmailSender Emails { get; } = new();

    /// <summary>
    /// Set by the browser tests: their app listens on Kestrel, with a certificate made for the run that the factory's own
    /// clients do not trust. Without it, clients talk to the in-memory test server.
    /// </summary>
    public Func<HttpClient>? NetworkClient { get; set; }

    /// <summary>A client that does not follow redirects, so tests can assert on them.</summary>
    public HttpClient CreateClientWithoutRedirects() =>
        NetworkClient?.Invoke()
        ?? CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = BaseAddress });

    /// <summary>
    /// The authenticator key of the seeded admin: two-factor sign-in is on for them, as the admin area
    /// requires. <see cref="Totp.Code"/> turns it into the code the phone would show.
    /// </summary>
    public string AdminAuthenticatorKey { get; private set; } = string.Empty;

    /// <summary>A client without auto-redirects, already logged in as the seeded admin (password and code).</summary>
    public async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = CreateClientWithoutRedirects();
        var login = await client.LoginWithCodeAsync(AdminEmail, AdminPassword, AdminAuthenticatorKey);
        if (login.StatusCode != HttpStatusCode.Redirect)
            throw new InvalidOperationException($"Admin login failed with status {login.StatusCode}.");

        return client;
    }

    /// <summary>
    /// A new admin (unique e-mail, random password), with two-factor sign-in on unless <paramref name="withTwoFactor"/> is
    /// <c>false</c>. Returns the authenticator key, or <c>null</c> without 2FA.
    /// </summary>
    public async Task<(string Email, string Password, string? Key)> CreateAdminAsync(bool withTwoFactor = true)
    {
        var email = $"admin-{Guid.NewGuid():N}@test.local";
        var password = $"Aa1!{Guid.NewGuid():N}";
        await WithServiceAsync<UserManager<AppUser>, bool>(async users =>
        {
            var user = new AppUser { UserName = email, Email = email, RegisteredAtUtc = DateTime.UtcNow };
            var created = await users.CreateAsync(user, password);
            var role = await users.AddToRoleAsync(user, Roles.Admin);
            return created.Succeeded && role.Succeeded ? true : throw new InvalidOperationException("Creating the test admin failed.");
        });

        return (email, password, withTwoFactor ? await EnableTwoFactorAsync(email) : null);
    }

    /// <summary>Turns two-factor sign-in on directly in Identity (as the set-up page would) and returns the key.</summary>
    public Task<string> EnableTwoFactorAsync(string email) =>
        WithServiceAsync<UserManager<AppUser>, string>(async users =>
        {
            var user = await users.FindByEmailAsync(email) ?? throw new InvalidOperationException("No such user.");
            await users.ResetAuthenticatorKeyAsync(user);
            var key = await users.GetAuthenticatorKeyAsync(user) ?? throw new InvalidOperationException("No authenticator key.");
            await users.SetTwoFactorEnabledAsync(user, true);
            return key;
        });

    /// <summary>Resolves a scoped service in its own scope, like a separate request would.</summary>
    public async Task<TResult> WithServiceAsync<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task InitializeAsync()
    {
        var sql = ContainerStart.StartWithOneRetryAsync(() => new MsSqlBuilder(SqlImage).Build());
        await Task.WhenAll(sql, _azurite.StartAsync());
        _sql = await sql;
        await Services.MigrateAndSeedAsync();
        AdminAuthenticatorKey = await EnableTwoFactorAsync(AdminEmail);
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        if (_sql is not null)
            await _sql.DisposeAsync();
        await _azurite.DisposeAsync();
    }

    private string BuildConnectionString() =>
        (_sql ?? throw new InvalidOperationException("The SQL Server container is not running."))
        .GetConnectionString() + ";Database=eShopMonolithTests";
}
