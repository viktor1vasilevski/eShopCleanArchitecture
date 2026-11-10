namespace eShopMonolith.Web.Options;

/// <summary>
/// Section <c>Observability</c>. Where the telemetry goes is <b>not</b> here: it follows the standard environment
/// settings (<c>APPLICATIONINSIGHTS_CONNECTION_STRING</c>, <c>OTEL_EXPORTER_OTLP_ENDPOINT</c>), so every tool and
/// every Azure guide works without translation.
/// </summary>
public sealed class ObservabilityOptions
{
    public const string SectionName = "Observability";

    /// <summary>
    /// Share of traces kept, 0.0–1.0. 1.0 (every request) while traffic is low; lower it when traffic (and cost)
    /// grows. Logs and metrics are never sampled.
    /// </summary>
    public double SamplingRatio { get; init; } = 1.0;
}
