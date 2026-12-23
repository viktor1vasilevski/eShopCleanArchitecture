using System.Threading.RateLimiting;
using eShopMonolith.Web.Options;

namespace eShopMonolith.Web.Extensions;

/// <summary>
/// Slows down password guessing, mass registration, review spam, MCP abuse and a script using up the paid
/// models (assistant, search); each policy a one-minute fixed window.
/// </summary>
public static class RateLimitingExtensions
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddShopRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var limits = configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>() ?? new RateLimitingOptions();

        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Per client IP: the visitor is not signed in yet.
            options.AddPolicy(RateLimitPolicies.Auth, context => FixedWindow(ByIp(context), limits.AuthPermitLimit));

            // Per customer: the user id is known (these actions require sign-in).
            options.AddPolicy(RateLimitPolicies.Reviews, context => FixedWindow(ByUserOrIp(context), limits.ReviewPermitLimit));
            options.AddPolicy(RateLimitPolicies.Orders, context => FixedWindow(ByUserOrIp(context), limits.OrderPermitLimit));
            options.AddPolicy(RateLimitPolicies.Assistant, context => FixedWindow(ByUserOrIp(context), limits.AssistantPermitLimit));

            // Per client IP, after authorization: it limits calls that carry a valid token.
            options.AddPolicy(RateLimitPolicies.Mcp, context => FixedWindow(ByIp(context), limits.McpPermitLimit));

            // Per client IP: anybody can call it. PayPal sends a refused message again.
            options.AddPolicy(RateLimitPolicies.Webhook, context => FixedWindow(ByIp(context), limits.WebhookPermitLimit));

            // Only a search: browsing calls no model, and "Back to the shop" on the 429 page must always work.
            options.AddPolicy(RateLimitPolicies.Search, context => string.IsNullOrWhiteSpace(context.Request.Query["search"])
                ? RateLimitPartition.GetNoLimiter("browsing")
                : FixedWindow(ByUserOrIp(context), limits.SearchPermitLimit));
        });
    }

    private static string ByIp(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static string ByUserOrIp(HttpContext context) => context.User.GetUserId() ?? ByIp(context);

    private static RateLimitPartition<string> FixedWindow(string partitionKey, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = Window });
}
