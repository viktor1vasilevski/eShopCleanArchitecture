using eShopMonolith.Application.Interfaces;
using eShopMonolith.Web.Options;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Web.Services;

/// <summary>
/// Absolute links for the account e-mails, built from the routes (<see cref="LinkGenerator"/>) and
/// <see cref="ShopOptions.PublicBaseUrl"/> – never from a request, because the background sender has none.
/// </summary>
internal sealed class AccountLinks(LinkGenerator links, IOptions<ShopOptions> options) : IAccountLinks
{
    public Uri ConfirmEmail(string userId, string token) => Build("ConfirmEmail", userId, token);

    public Uri ResetPassword(string userId, string token) => Build("ResetPassword", userId, token);

    private Uri Build(string action, string userId, string token)
    {
        var baseUrl = options.Value.PublicBaseUrl
            ?? throw new InvalidOperationException($"{ShopOptions.SectionName}:PublicBaseUrl is not configured.");

        // The route values are escaped here (an Identity token contains '+', '/' and '=').
        var url = links.GetUriByAction(
            action, "Account", new { userId, token },
            baseUrl.Scheme, new HostString(baseUrl.Authority), new PathString(baseUrl.AbsolutePath.TrimEnd('/')));

        return url is null
            ? throw new InvalidOperationException($"No route to Account/{action}.")
            : new Uri(url);
    }
}
