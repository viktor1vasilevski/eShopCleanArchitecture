namespace eShopMonolith.Infrastructure.Options;

/// <summary>Bound from <c>AuditTrail</c>. How long audit entries are kept and how often old ones are deleted.</summary>
public sealed class AuditTrailOptions
{
    public const string SectionName = "AuditTrail";

    /// <summary>Entries older than this are deleted. One year: enough to answer "who changed this?" for a dev shop.</summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(365);

    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromDays(1);
}
