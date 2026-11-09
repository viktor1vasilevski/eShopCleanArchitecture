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
        services.AddScoped<IProductImageService, ProductImageService>();

        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<IReviewModerationService, ReviewModerationService>();
        services.AddScoped<IReviewQueryService, ReviewQueryService>();
        services.AddScoped<ICustomerService, CustomerService>();

        return services;
    }
}
