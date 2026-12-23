using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Validations.Account;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.Application.Extensions;

public static class ApplicationServiceCollectionExtensions
{
    /// <summary>Registers validators and the application services.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Validators hold no state, so one instance each is enough.
        services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>(ServiceLifetime.Singleton);

        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IProductSearchIndexer, ProductSearchIndexer>();
        services.AddScoped<IShoppingAssistant, ShoppingAssistant>();
        services.AddScoped<IShopStatisticsService, ShopStatisticsService>();
        services.AddScoped<IProductImageService, ProductImageService>();
        services.AddScoped<ProductImageFiles>();
        services.AddScoped<IProductPricing, ProductPricing>();
        services.AddScoped<IDiscountAdminService, DiscountAdminService>();

        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<IReviewModerationService, ReviewModerationService>();
        services.AddScoped<IReviewQueryService, ReviewQueryService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IAccountService, AccountService>();

        services.AddScoped<IBasketService, BasketService>();
        services.AddScoped<ICheckoutService, CheckoutService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IOrderAdminService, OrderAdminService>();
        services.AddScoped<ICustomerAdminService, CustomerAdminService>();

        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IPaymentProcessor, PaymentProcessor>();
        services.AddScoped<IPaymentNotificationService, PaymentNotificationService>();
        services.AddScoped<PaymentCollector>();
        services.AddScoped<PaymentRefunder>();

        services.AddScoped<OrderEventRecorder>();
        services.AddScoped<AccountEmailComposer>();
        services.AddScoped<IOutboxProcessor, OutboxProcessor>();

        // Business metrics; IMeterFactory comes from the host (registered by every .NET 8+ host builder).
        services.AddSingleton<ShopMetrics>();

        return services;
    }
}
