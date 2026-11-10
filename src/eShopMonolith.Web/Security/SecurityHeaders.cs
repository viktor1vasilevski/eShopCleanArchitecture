namespace eShopMonolith.Web.Security;

/// <summary>
/// Response headers that tell the <b>browser</b> how to protect the user – against attacks the server cannot see.
/// Plain strings, no package: each line says what it does.
/// </summary>
public static class SecurityHeaders
{
    /// <summary>
    /// Content Security Policy: what the page may load and run. Only our own files (<c>'self'</c>) – no inline
    /// <c>&lt;script&gt;</c>, no <c>onclick=</c>, no <c>style=</c> (no <c>'unsafe-inline'</c>): if HTML is ever injected
    /// into a page, its script does not run. An architecture test keeps the views free of inline code.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self'; " +
        // data: Bootstrap's built-in SVG icons (in its CSS); blob: the product image preview before upload.
        "img-src 'self' data: blob:; " +
        "font-src 'self'; " +
        "connect-src 'self'; " +
        // Forms may only be sent to us (an injected <form action="https://evil..."> would not submit).
        "form-action 'self'; " +
        // No other site may show our pages in a frame (clickjacking).
        "frame-ancestors 'none'; " +
        "base-uri 'self'; " +
        "object-src 'none'";

    /// <summary>
    /// Development only: the browser-refresh (hot reload) script talks to the SDK over a local WebSocket on another
    /// port, which <c>connect-src 'self'</c> would block.
    /// </summary>
    public const string DevelopmentConnectSources = "connect-src 'self' ws://localhost:* wss://localhost:*";

    /// <summary>
    /// Adds the headers to every response – pages, static files, redirects and error pages. Registered first in the
    /// pipeline; the headers are set when the response starts (<c>OnStarting</c>), so even a response that the
    /// exception handler has cleared and re-rendered carries them.
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, bool isDevelopment)
    {
        var policy = isDevelopment
            ? ContentSecurityPolicy.Replace("connect-src 'self'", DevelopmentConnectSources, StringComparison.Ordinal)
            : ContentSecurityPolicy;

        return app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.ContentSecurityPolicy = policy;
                // Do not guess a file's type from its content (an uploaded "image" is never run as a script).
                headers.XContentTypeOptions = "nosniff";
                // Other sites see only our origin, never the path or query (search terms, order ids).
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                // Old browsers that do not know frame-ancestors.
                headers.XFrameOptions = "DENY";
                // Browser features the shop never uses are switched off for the page and anything it embeds.
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                // Our window shares nothing with windows opened from other sites (and vice versa).
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                return Task.CompletedTask;
            });

            await next(context);
        });
    }
}
