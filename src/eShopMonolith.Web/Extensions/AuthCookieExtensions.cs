using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Extensions;

/// <summary>The app's three cookies: sign-in (Identity), anti-forgery and TempData.</summary>
public static class AuthCookieExtensions
{
    /// <summary>
    /// Outside Development every cookie is <c>Secure</c>: the browser never sends it over plain HTTP, whatever a proxy or
    /// a mistyped http:// link does. (Measured in Phase 12: the anti-forgery cookie had no <c>Secure</c> flag in Azure –
    /// its default is "never".) Development keeps <c>SameAsRequest</c> for <c>http://localhost</c>.
    /// </summary>
    public static IServiceCollection AddShopCookies(this IServiceCollection services, bool isDevelopment)
    {
        var secure = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.LogoutPath = "/Account/Logout";
            options.AccessDeniedPath = "/Account/AccessDenied";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = secure;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.SlidingExpiration = true;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
        });
        services.Configure<AntiforgeryOptions>(options => options.Cookie.SecurePolicy = secure);
        services.Configure<CookieTempDataProviderOptions>(options => options.Cookie.SecurePolicy = secure);

        return services;
    }
}
