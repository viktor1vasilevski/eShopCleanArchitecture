namespace eShopMonolith.Web.Security;

/// <summary>Headers that tell the <b>browser</b> how to protect the user against attacks the server cannot see.</summary>
public static class SecurityHeaders
{
    /// <summary>
    /// Only our own files, no inline code (no <c>'unsafe-inline'</c>): injected HTML cannot run a script. An architecture
    /// test keeps the views free of inline code.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; " +
        // One exception, for one response: the card page (AllowEmbeddedSite).
        "script-src 'self'; " +
        "style-src 'self'; " +
        // data: Bootstrap's built-in SVG icons (in its CSS).
        "img-src 'self' data:; " +
        "font-src 'self'; " +
        "connect-src 'self'; " +
        // An injected form cannot post elsewhere. One exception, for one response: the consent page (AllowFormTarget).
        "form-action 'self'; " +
        // No other site may show our pages in a frame (clickjacking).
        "frame-ancestors 'none'; " +
        "base-uri 'self'; " +
        "object-src 'none'";

    /// <summary>Development only: hot reload's local WebSocket, which <c>connect-src 'self'</c> would block.</summary>
    public const string DevelopmentConnectSources = "connect-src 'self' ws://localhost:* wss://localhost:*";

    private const string FormAction = "form-action 'self'";

    private static readonly object FormTargetKey = new();
    private static readonly object EmbeddedSiteKey = new();

    /// <summary>
    /// For this response, forms may also lead to <paramref name="target"/>'s origin: browsers apply <c>form-action</c> to
    /// the redirect after a submission. Only with a URL <b>validated</b> on the server, never one a visitor chose.
    /// </summary>
    public static void AllowFormTarget(this HttpContext context, Uri target)
    {
        if (!target.IsAbsoluteUri || (target.Scheme != Uri.UriSchemeHttps && target.Scheme != Uri.UriSchemeHttp))
            throw new ArgumentException("Only an absolute http(s) URL can be a form target.", nameof(target));

        context.Items[FormTargetKey] = target.GetLeftPart(UriPartial.Authority);
    }

    /// <summary>
    /// For this response, <paramref name="site"/> may run its script, show its frames and be called. Its script can do
    /// whatever the customer can, so only for a site the shop trusts with money, on a page that holds nothing else (ADR 0020).
    /// </summary>
    public static void AllowEmbeddedSite(this HttpContext context, Uri site)
    {
        if (!site.IsAbsoluteUri || site.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("Only an absolute https URL can be embedded.", nameof(site));

        context.Items[EmbeddedSiteKey] = site.GetLeftPart(UriPartial.Authority);
    }

    private static string PolicyFor(HttpContext context, string policy)
    {
        if (context.Items.TryGetValue(FormTargetKey, out var target))
            policy = policy.Replace(FormAction, $"{FormAction} {target}", StringComparison.Ordinal);
        if (context.Items.TryGetValue(EmbeddedSiteKey, out var site))
        {
            policy = policy
                .Replace("script-src 'self'", $"script-src 'self' {site}", StringComparison.Ordinal)
                .Replace("connect-src 'self'", $"connect-src 'self' {site}", StringComparison.Ordinal)
                + $"; frame-src {site}";
        }

        return policy;
    }

    /// <summary>
    /// Registered first; set in <c>OnStarting</c>, so even a response the exception handler cleared carries them.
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
                headers.ContentSecurityPolicy = PolicyFor(context, policy);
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
