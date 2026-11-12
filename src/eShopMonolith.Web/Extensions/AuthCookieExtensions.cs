namespace eShopMonolith.Web.Extensions;

/// <summary>The Identity sign-in cookie: where to send the user, and how the cookie is protected.</summary>
public static class AuthCookieExtensions
{
    public static IServiceCollection AddShopAuthCookie(this IServiceCollection services) =>
        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.LogoutPath = "/Account/Logout";
            options.AccessDeniedPath = "/Account/AccessDenied";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.SlidingExpiration = true;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
        });
}
