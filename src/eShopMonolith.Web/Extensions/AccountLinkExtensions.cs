using eShopMonolith.Application.Interfaces;
using eShopMonolith.Web.Options;
using eShopMonolith.Web.Services;

namespace eShopMonolith.Web.Extensions;

/// <summary>The links in account e-mails (<see cref="IAccountLinks"/>) and the setting they need.</summary>
public static class AccountLinkExtensions
{
    public static IServiceCollection AddAccountLinks(this IServiceCollection services)
    {
        // Missing or wrong, it fails at startup – not hours later, when the first e-mail is sent with a broken link.
        services.AddOptions<ShopOptions>()
            .Validate(
                o => o.PublicBaseUrl is { IsAbsoluteUri: true, Scheme: "https" or "http", Query: "", Fragment: "" },
                $"{ShopOptions.SectionName}:PublicBaseUrl must be the shop's absolute http(s) address, e.g. https://shop.example.");

        return services.AddSingleton<IAccountLinks, AccountLinks>();
    }
}
