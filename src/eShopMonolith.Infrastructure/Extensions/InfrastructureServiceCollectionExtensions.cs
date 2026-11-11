using Azure.Communication.Email;
using Azure.Identity;
using eShopMonolith.Infrastructure.Messaging;
using Azure.Storage.Blobs;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.HealthChecks;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.Infrastructure.Interceptors;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.Infrastructure.Repositories;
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

    /// <summary>Registers the database, the repositories, the unit of work, Identity and the image storage.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<AuditInterceptor>();

        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
            options
                .UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())
                .AddInterceptors(serviceProvider.GetRequiredService<AuditInterceptor>()));

        // The context is the unit of work: same scoped instance, so every repository saves together.
        services.AddScoped<IUnitOfWork>(serviceProvider => serviceProvider.GetRequiredService<AppDbContext>());
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        // Specific repositories only where the generic one is not enough (decision 1 in docs/OVERVIEW.md).
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IReviewRepository, ReviewRepository>();
        services.AddScoped<IBasketRepository, BasketRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IDiscountRepository, DiscountRepository>();

        services
            .AddIdentity<AppUser, IdentityRole>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
                options.User.RequireUniqueEmail = true;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();

        services.AddOptions<AdminSeedOptions>().Bind(configuration.GetSection(AdminSeedOptions.SectionName));
        services.AddScoped<IdentitySeeder>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<ICustomerDirectory, CustomerDirectory>();
        services.AddScoped<IAdminLookup, AdminLookup>();

        services.AddBlobStorage(configuration);
        services.AddOutbox(configuration);

        return services;
    }

    /// <summary>The outbox processor (a background service) and the e-mail sender.</summary>
    private static void AddOutbox(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IOutboxRepository, OutboxRepository>();

        services.AddOptions<OutboxOptions>()
            .Bind(configuration.GetSection(OutboxOptions.SectionName))
            .Validate(o => o.PollInterval > TimeSpan.Zero, "The outbox poll interval must be positive.")
            .ValidateOnStart();
        services.AddHostedService<OutboxBackgroundService>();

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
            services.AddSingleton(_ => new EmailClient(email.Endpoint, new DefaultAzureCredential()));
            services.AddSingleton<IEmailSender, AcsEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender, LogOnlyEmailSender>();
        }
    }

    /// <summary>Adds a readiness check for the image storage. Call on the host's <see cref="IHealthChecksBuilder"/>.</summary>
    public static IHealthChecksBuilder AddBlobStorageCheck(this IHealthChecksBuilder builder, string name, IEnumerable<string> tags) =>
        builder.AddCheck<BlobStorageHealthCheck>(name, tags: tags);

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
                ? new BlobServiceClient(options.ServiceUri, new DefaultAzureCredential(), clientOptions)
                : new BlobServiceClient(options.ConnectionString, clientOptions);
        });

        services.AddSingleton<ProductImageContainer>();
        services.AddSingleton<IProductImageStorage, BlobProductImageStorage>();
    }
}
