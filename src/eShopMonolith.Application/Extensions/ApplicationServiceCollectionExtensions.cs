using eShopMonolith.Application.Validations.Account;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.Application.Extensions;

public static class ApplicationServiceCollectionExtensions
{
    /// <summary>Registers validators and (from Phase 2 on) the application services.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Validators hold no state, so one instance each is enough.
        services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>(ServiceLifetime.Singleton);

        return services;
    }
}
