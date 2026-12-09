namespace eShopMonolith.Web.Options;

/// <summary>
/// Bound from <c>Observability</c>. Where telemetry goes is <b>not</b> here: the standard environment settings decide.
/// </summary>
public sealed class ObservabilityOptions
{
    public const string SectionName = "Observability";

    /// <summary>0.0–1.0; lower it when traffic (and cost) grows. Logs and metrics are never sampled.</summary>
    public double SamplingRatio { get; init; } = 1.0;
}
