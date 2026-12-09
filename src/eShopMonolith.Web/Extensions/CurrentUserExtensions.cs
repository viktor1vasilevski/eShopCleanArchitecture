using eShopMonolith.Application.Interfaces;
using eShopMonolith.Web.Services;

namespace eShopMonolith.Web.Extensions;

public static class CurrentUserExtensions
{
    /// <summary>Call after <c>AddInfrastructure</c>: this registration replaces Infrastructure's "always the system".</summary>
    public static IServiceCollection AddCurrentUser(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        return services.AddSingleton<ICurrentUser, HttpCurrentUser>();
    }
}
