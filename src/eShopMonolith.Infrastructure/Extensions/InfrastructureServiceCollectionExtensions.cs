using System.Security.Claims;
using Azure.Communication.Email;
using Azure.Storage.Blobs;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Settings;
using eShopMonolith.Infrastructure.Assistant;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.AzureOpenAi;
using eShopMonolith.Infrastructure.Background;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.HealthChecks;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.Infrastructure.Interceptors;
using eShopMonolith.Infrastructure.Messaging;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.Infrastructure.Payments;
using eShopMonolith.Infrastructure.Repositories;
using eShopMonolith.Infrastructure.Search;
using eShopMonolith.Infrastructure.Seed;
using eShopMonolith.Infrastructure.Services;
using eShopMonolith.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Extensions;

public static class InfrastructureServiceCollectionExtensions
{
    public const string ConnectionStringName = "eShopMonolith";

    /// <summary>How long a blocked customer or an old password can stay signed in at most.</summary>
    public static readonly TimeSpan SecurityStampInterval = TimeSpan.FromMinutes(5);

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // TryAdd: a host that registered its own clock first (e.g. a fake one) keeps it.
        services.TryAddSingleton(TimeProvider.System);

        services.AddDatabase(configuration);
        services.AddRepositories();
        services.AddShopIdentity(configuration);
        services.AddBlobStorage(configuration);
        services.AddOutbox(configuration);
        services.AddAuditTrail(configuration);
        services.AddBackgroundWork(configuration);
        services.AddOAuthStores();
        services.AddSemanticSearch(configuration);
        services.AddShoppingAssistant(configuration);
        services.AddPayments(configuration);

        return services;
    }

    /// <summary>PayPal's sandbox with the keys from <c>PayPalUs</c>; without them only payment on delivery is offered.</summary>
    internal static void AddPayments(this IServiceCollection services, IConfiguration configuration)
    {
        var paymentSection = configuration.GetSection(PaymentOptions.SectionName);
        services.AddOptions<PaymentOptions>()
            .Bind(paymentSection)
            .Validate(o => o.HoldTime > TimeSpan.Zero && o.HoldTime < PayPalSandbox.CaptureWindow,
                $"{PaymentOptions.SectionName}:HoldTime must be positive and shorter than the {PayPalSandbox.CaptureWindow.TotalHours:0} hours PayPal gives to take the money.")
            .ValidateOnStart();
        services.AddSingleton(new PaymentSettings((paymentSection.Get<PaymentOptions>() ?? new PaymentOptions()).HoldTime));

        var payPalSection = configuration.GetSection(PayPalOptions.SectionName);
        services.AddOptions<PayPalOptions>()
            .Bind(payPalSection)
            .Validate(o => o.IsComplete,
                $"Set both {PayPalOptions.SectionName}:ClientId and {PayPalOptions.SectionName}:ClientSecret, or neither; {PayPalOptions.SectionName}:WebhookId only together with them.")
            .ValidateOnStart();

        services.AddSingleton<ISweepTask, PaymentSweepTask>();

        var payPal = payPalSection.Get<PayPalOptions>() ?? new PayPalOptions();
        if (payPal.HasWebhook)
            services.AddSingleton<IPaymentNotificationReader, PayPalNotificationReader>();
        else
            services.AddSingleton<IPaymentNotificationReader, DisabledPaymentNotificationReader>();

        if (!payPal.IsConfigured)
        {
            services.AddSingleton<IPaymentGateway, DisabledPaymentGateway>();
            return;
        }

        services.AddHttpClient(PayPalOptions.HttpClientName, client =>
            {
                client.BaseAddress = PayPalSandbox.Api;
                client.Timeout = TimeSpan.FromSeconds(15);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            // The gateway logs what matters; the default logging would add headers and addresses at its lowest level.
            .RemoveAllLoggers();
        services.AddSingleton<PayPalAccessTokens>();
        services.AddSingleton<PayPalClient>();
        services.AddSingleton<PayPalGateway>();
        services.AddSingleton<IPaymentGateway>(serviceProvider => serviceProvider.GetRequiredService<PayPalGateway>());
    }

    /// <summary>
    /// A chat model in the same Azure OpenAI account as the search (<c>SemanticSearch:Endpoint</c>), with the same
    /// sign-in. Without a deployment, or without the endpoint, the assistant is not offered.
    /// </summary>
    private static void AddShoppingAssistant(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(ShoppingAssistantOptions.SectionName);
        services.AddOptions<ShoppingAssistantOptions>()
            .Bind(section)
            .Validate(o => o.DailyMessageLimit > 0,
                $"{ShoppingAssistantOptions.SectionName}:DailyMessageLimit must be at least 1.")
            .ValidateOnStart();

        var assistant = section.Get<ShoppingAssistantOptions>() ?? new ShoppingAssistantOptions();
        services.AddSingleton(new ShoppingAssistantLimits(assistant.DailyMessageLimit));

        var endpoint = configuration.GetSection(SemanticSearchOptions.SectionName).Get<SemanticSearchOptions>()?.Endpoint;
        if (!assistant.IsConfigured || endpoint is null)
        {
            services.AddSingleton<IAssistantModel, DisabledAssistantModel>();
            return;
        }

        services.AddSingleton<IAssistantModel>(_ => new AzureOpenAiAssistantModel(
            AzureOpenAiClients.CreateAssistantChatClient(endpoint, assistant.Deployment!, configuration.CreateAzureCredential())));
    }

    /// <summary>
    /// Azure OpenAI with the app's managed identity (or your <c>az login</c> locally); the account has no keys. Without an
    /// endpoint the search is by name only and nothing is embedded.
    /// </summary>
    private static void AddSemanticSearch(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SemanticSearchOptions.SectionName);
        services.AddOptions<SemanticSearchOptions>()
            .Bind(section)
            .Validate(o => o.MaxDistance is > 0 and < 2,
                $"{SemanticSearchOptions.SectionName}:MaxDistance must be between 0 and 2 (cosine distance).")
            .Validate(o => !o.IsConfigured || !string.IsNullOrWhiteSpace(o.Deployment),
                $"{SemanticSearchOptions.SectionName}:Deployment is required when {SemanticSearchOptions.SectionName}:Endpoint is set.")
            .ValidateOnStart();

        services.AddScoped<IProductSearchIndex, ProductSearchIndex>();
        services.AddSingleton<ISweepTask, ProductSearchIndexingTask>();

        var search = section.Get<SemanticSearchOptions>() ?? new SemanticSearchOptions();
        if (!search.IsConfigured)
        {
            services.AddSingleton<ITextEmbedder, DisabledTextEmbedder>();
            return;
        }

        services.AddSingleton(_ => AzureOpenAiClients.CreateEmbeddingGenerator(search, configuration.CreateAzureCredential()));
        services.AddSingleton<ITextEmbedder, AzureOpenAiTextEmbedder>();
    }

    /// <summary>
    /// OpenIddict's stores, client seeding and pruning. The authorization server itself is configured by the host,
    /// next to the MCP endpoint.
    /// </summary>
    private static void AddOAuthStores(this IServiceCollection services)
    {
        services.AddOpenIddict()
            .AddCore(core => core.UseEntityFrameworkCore().UseDbContext<AppDbContext>());

        services.AddOptions<OAuthOptions>();
        services.AddScoped<OAuthClientSeeder>();
        services.AddScoped<OAuthGrants>();
        services.AddScoped<IMcpConnections, McpConnections>();
        services.AddSingleton<ISweepTask, OAuthPruningTask>();
    }

    /// <summary>
    /// Seeds roles and the first admin in the first sweep, not at start-up, so a cold start does not wake the database.
    /// </summary>
    public static IServiceCollection AddIdentitySeedingInBackground(this IServiceCollection services)
    {
        services.AddSingleton<ISweepTask, IdentitySeedingTask>();
        return services;
    }

    private static void AddBackgroundWork(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<BackgroundWorkOptions>()
            .Bind(configuration.GetSection(BackgroundWorkOptions.SectionName))
            .Validate(o => o.SweepInterval > TimeSpan.Zero && o.ActivityWindow > TimeSpan.Zero
                    && o.CheckInterval > TimeSpan.Zero && o.FailureRetryDelay > TimeSpan.Zero,
                "The background work intervals must be positive.")
            // Otherwise a request could come and go between two looks, and its sweep would be missed.
            .Validate(o => o.CheckInterval <= o.ActivityWindow,
                $"{BackgroundWorkOptions.SectionName}:CheckInterval must not be longer than ActivityWindow.")
            .Validate(o => o.MaxFailureRetryDelay >= o.FailureRetryDelay,
                $"{BackgroundWorkOptions.SectionName}:MaxFailureRetryDelay must not be shorter than FailureRetryDelay.")
            .ValidateOnStart();

        services.AddHostedService<BackgroundWorkService>();
    }

    /// <summary>The read side and the retention; the writing is an interceptor.</summary>
    private static void AddAuditTrail(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuditTrailOptions>()
            .Bind(configuration.GetSection(AuditTrailOptions.SectionName))
            .Validate(o => o.Retention > TimeSpan.Zero && o.CleanupInterval > TimeSpan.Zero,
                "The audit trail retention and cleanup interval must be positive.")
            .ValidateOnStart();

        services.AddScoped<IActivityLog, ActivityLog>();
        services.AddScoped<AuditTrailCleanup>();
        services.AddSingleton<ISweepTask, AuditRetentionTask>();
    }

    public static IHealthChecksBuilder AddBlobStorageCheck(this IHealthChecksBuilder builder, string name, IEnumerable<string> tags) =>
        builder.AddCheck<BlobStorageHealthCheck>(name, tags: tags);

    private static void AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");

        services.AddSingleton<AuditInterceptor>();
        services.AddSingleton<AuditTrailInterceptor>();
        // When the database was last used (so the background work never wakes it) and the signal for new outbox
        // messages (so nothing polls for them).
        services.AddSingleton<DatabaseActivity>();
        services.AddSingleton<DatabaseActivityInterceptor>();
        services.AddSingleton<OutboxSignal>();
        services.AddSingleton<OutboxSignalInterceptor>();
        // The web app registers the request's user after this, which replaces it.
        services.TryAddSingleton<ICurrentUser, SystemCurrentUser>();

        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
            options
                .UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())
                // Order matters: the timestamps first, then the audit trail (which ignores them).
                .AddInterceptors(
                    serviceProvider.GetRequiredService<AuditInterceptor>(),
                    serviceProvider.GetRequiredService<AuditTrailInterceptor>(),
                    serviceProvider.GetRequiredService<OutboxSignalInterceptor>(),
                    serviceProvider.GetRequiredService<DatabaseActivityInterceptor>()));

        // Same scoped instance, so every repository saves together.
        services.AddScoped<IUnitOfWork>(serviceProvider => serviceProvider.GetRequiredService<AppDbContext>());
    }

    private static void AddRepositories(this IServiceCollection services)
    {
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));

        // Specific repositories only where the generic one is not enough (decision 1 in docs/OVERVIEW.md).
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IReviewRepository, ReviewRepository>();
        services.AddScoped<IBasketRepository, BasketRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IDiscountRepository, DiscountRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IAssistantUsageRepository, AssistantUsageRepository>();
    }

    private static void AddShopIdentity(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddIdentity<AppUser, IdentityRole>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
                options.User.RequireUniqueEmail = true;
                // Reset links get their own provider (and so their own lifespan); confirmation links use the default one.
                options.Tokens.PasswordResetTokenProvider = AccountTokens.PasswordResetProviderName;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<PasswordResetTokenProvider>(AccountTokens.PasswordResetProviderName)
            .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
            .AddSignInManager<ShopSignInManager>();

        // The default provider makes the confirmation tokens; the reset provider has its own options type.
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = AccountTokens.EmailConfirmationLifespan);
        services.Configure<PasswordResetTokenProviderOptions>(o =>
        {
            // Its own data-protection purpose: a confirmation token can never be used as a reset token.
            o.Name = AccountTokens.PasswordResetProviderName;
            o.TokenLifespan = AccountTokens.PasswordResetLifespan;
        });

        // A blocked customer or a changed password ends other sessions within this time (default 30 minutes); the
        // price is one small query per signed-in user every 5 minutes.
        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = SecurityStampInterval;
            // The check builds the principal anew and would drop "amr": the admin would lose "signed in with a second
            // factor" every 5 minutes. Carry it over.
            options.OnRefreshingPrincipal = context =>
            {
                if (context.NewPrincipal?.Identity is ClaimsIdentity identity && context.CurrentPrincipal is { } current)
                {
                    foreach (var claim in current.FindAll(AuthenticationMethods.ClaimType))
                    {
                        if (!identity.HasClaim(claim.Type, claim.Value))
                            identity.AddClaim(new Claim(claim.Type, claim.Value));
                    }
                }

                return Task.CompletedTask;
            };
        });

        services.AddOptions<AdminSeedOptions>().Bind(configuration.GetSection(AdminSeedOptions.SectionName));
        services.AddScoped<IdentitySeeder>();

        // The account rules live in Application and reach Identity through this port.
        services.AddScoped<IIdentityAccounts, IdentityAccounts>();
        services.AddScoped<ISecurityEvents, SecurityEvents>();
        services.AddScoped<ICredentialService, CredentialService>();
        services.AddScoped<ITwoFactorService, TwoFactorService>();
        services.AddScoped<ICustomerDirectory, CustomerDirectory>();
        services.AddScoped<IAdminLookup, AdminLookup>();
        services.AddScoped<IAccountEmailContent, AccountEmailContent>();
    }

    /// <summary>Azure (managed identity) or Azurite (connection string).</summary>
    private static void AddBlobStorage(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<BlobStorageOptions>()
            .Bind(configuration.GetSection(BlobStorageOptions.SectionName))
            .Validate(o => (o.ServiceUri is not null) != !string.IsNullOrWhiteSpace(o.ConnectionString),
                $"Set exactly one of {BlobStorageOptions.SectionName}:ServiceUri (Azure) or {BlobStorageOptions.SectionName}:ConnectionString (Azurite).")
            .Validate(o => !string.IsNullOrWhiteSpace(o.ContainerName), "The blob container name is required.")
            .ValidateOnStart();

        services.AddSingleton(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<BlobStorageOptions>>().Value;
            var clientOptions = new BlobClientOptions
            {
                Retry = { MaxRetries = 3, NetworkTimeout = TimeSpan.FromSeconds(30) },
            };

            // Azure: managed identity (or your `az login` when running locally against Azure). No account keys.
            return options.ServiceUri is not null
                ? new BlobServiceClient(options.ServiceUri, configuration.CreateAzureCredential(), clientOptions)
                : new BlobServiceClient(options.ConnectionString, clientOptions);
        });

        services.AddSingleton<ProductImageContainer>();
        services.AddSingleton<IProductImageStorage, BlobProductImageStorage>();

        services.AddProductImageDownloads(configuration);
    }

    /// <summary>Downloads only from allowed hosts (ADR 0015).</summary>
    private static void AddProductImageDownloads(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ProductImageDownloadOptions>()
            .Bind(configuration.GetSection(ProductImageDownloadOptions.SectionName))
            .Validate(o => o.AllowedHosts.Length > 0 && o.AllowedHosts.All(h => Uri.CheckHostName(h) == UriHostNameType.Dns),
                $"{ProductImageDownloadOptions.SectionName}:AllowedHosts must list host names (no wildcards, ports or addresses).")
            .Validate(o => o.Timeout > TimeSpan.Zero && o.MaxRedirects >= 0,
                $"{ProductImageDownloadOptions.SectionName}:Timeout must be positive and MaxRedirects not negative.")
            .ValidateOnStart();

        services.AddHttpClient<IProductImageDownloader, HttpProductImageDownloader>(ProductImageDownloadOptions.HttpClientName, client =>
            {
                // The downloader's own timeout covers the whole download; this is only the outer bound.
                client.Timeout = TimeSpan.FromMinutes(1);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("eShopMonolith/1.0 (product images)");
            })
            // Redirects are followed by the downloader, which checks every hop against the allowlist.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
    }

    private static void AddOutbox(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OutboxOptions>()
            .Bind(configuration.GetSection(OutboxOptions.SectionName))
            .Validate(o => o.SentRetention > TimeSpan.Zero && o.FailedRetention > TimeSpan.Zero && o.RetentionInterval > TimeSpan.Zero,
                "The outbox retention periods and interval must be positive.")
            .ValidateOnStart();
        services.AddSingleton<ISweepTask, OutboxRetentionTask>();

        var emailSection = configuration.GetSection(EmailOptions.SectionName);
        services.AddOptions<EmailOptions>()
            .Bind(emailSection)
            .Validate(o => !o.IsConfigured || !string.IsNullOrWhiteSpace(o.SenderAddress),
                $"{EmailOptions.SectionName}:SenderAddress is required when {EmailOptions.SectionName}:Endpoint is set.")
            .ValidateOnStart();

        var email = emailSection.Get<EmailOptions>() ?? new EmailOptions();
        if (email.IsConfigured)
        {
            // Azure: the app's managed identity (or your `az login` locally). No connection string, no key.
            services.AddSingleton(_ => new EmailClient(email.Endpoint, configuration.CreateAzureCredential()));
            services.AddSingleton<IEmailSender, AcsEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender, LogOnlyEmailSender>();
        }
    }
}
