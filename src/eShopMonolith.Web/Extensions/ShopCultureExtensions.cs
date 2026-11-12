using System.Globalization;
using Microsoft.AspNetCore.Localization;

namespace eShopMonolith.Web.Extensions;

/// <summary>
/// One fixed culture for parsing and formatting, so "999.99" means the same on every machine and server – whatever
/// the browser's language or the server's regional settings.
/// </summary>
public static class ShopCultureExtensions
{
    public static IApplicationBuilder UseShopCulture(this IApplicationBuilder app)
    {
        var shopCulture = new CultureInfo("en-US");
        return app.UseRequestLocalization(new RequestLocalizationOptions
        {
            DefaultRequestCulture = new RequestCulture(shopCulture),
            SupportedCultures = [shopCulture],
            SupportedUICultures = [shopCulture],
        });
    }
}
