using Microsoft.AspNetCore.Diagnostics;

namespace eShopMonolith.Web.Extensions;

/// <summary>Addresses that a program calls, not a person: bare status codes instead of the HTML status page.</summary>
public static class ProgramAddressExtensions
{
    /// <summary>
    /// After <c>UseStatusCodePages…</c>. Switched off, the address answers a plain <b>404</b> itself: routing would say 405
    /// for a POST, and the re-run status page a 400.
    /// </summary>
    public static IApplicationBuilder UseProgramAddress(this IApplicationBuilder app, PathString path, Func<HttpContext, bool> isOn) =>
        app.Use((context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments(path))
                return next(context);

            context.SkipStatusPage();
            if (isOn(context))
                return next(context);

            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        });

    public static void SkipStatusPage(this HttpContext context)
    {
        if (context.Features.Get<IStatusCodePagesFeature>() is { } statusCodePages)
            statusCodePages.Enabled = false;
    }
}
