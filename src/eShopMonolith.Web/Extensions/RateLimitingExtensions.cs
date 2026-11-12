using System.Threading.RateLimiting;
using eShopMonolith.Web.Options;

namespace eShopMonolith.Web.Extensions;

/// <summary>
/// Slows down password guessing, mass registration, review spam and MCP abuse. Every policy is a fixed window of one
/// minute; the limits come from <see cref="RateLimitingOptions"/>. The endpoints choose a policy by name
/// (<see cref="RateLimitPolicies"/>).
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

            // The MCP endpoint, per client IP. Runs after authorization, so it limits calls that carry the right API key.
            options.AddPolicy(RateLimitPolicies.Mcp, context => FixedWindow(ByIp(context), limits.McpPermitLimit));
        });
    }

    private static string ByIp(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static string ByUserOrIp(HttpContext context) => context.User.GetUserId() ?? ByIp(context);

    /// <summary>One counter per <paramref name="partitionKey"/>: at most <paramref name="permitLimit"/> requests per minute.</summary>
    private static RateLimitPartition<string> FixedWindow(string partitionKey, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = Window });
}
