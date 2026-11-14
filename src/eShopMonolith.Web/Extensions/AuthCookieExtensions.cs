using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Extensions;

/// <summary>The app's cookies: sign-in and "remember this device" (Identity), anti-forgery and TempData.</summary>
public static class AuthCookieExtensions
{
    /// <summary>How long a browser may skip the two-factor code after the admin ticked "don't ask on this device".</summary>
    public static readonly TimeSpan RememberDeviceLifetime = TimeSpan.FromDays(RememberDeviceDays);

    public const int RememberDeviceDays = 30;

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
        // "Don't ask for a code on this device" (Phase 17). Whoever holds this cookie needs only the password, so it gets
        // the sign-in cookie's flags. Not sliding: the code is asked again 30 days after it was entered, however often
        // the browser signs in meanwhile.
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorRememberMeScheme, options =>
        {
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = secure;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.SlidingExpiration = false;
            options.ExpireTimeSpan = RememberDeviceLifetime;
        });
        services.Configure<AntiforgeryOptions>(options => options.Cookie.SecurePolicy = secure);
        services.Configure<CookieTempDataProviderOptions>(options => options.Cookie.SecurePolicy = secure);

        return services;
    }
}
