namespace eShopMonolith.Web.Options;

/// <summary>Bound from <c>RateLimiting</c>. Requests per minute; defaults suit a person, not a script.</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Login attempts per IP address.</summary>
    public int AuthPermitLimit { get; set; } = 10;
}

public static class RateLimitPolicies
{
    public const string Auth = "auth";
}
