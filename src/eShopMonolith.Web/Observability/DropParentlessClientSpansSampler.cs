using System.Diagnostics;
using OpenTelemetry.Trace;

namespace eShopMonolith.Web.Observability;

/// <summary>
/// Drops a <b>client</b> span with <b>no parent</b> – the background work's empty claims and housekeeping, one-span
/// traces that are noise and cost. Real outbox work has its <c>Outbox.ProcessDue</c> parent and is kept.
/// </summary>
public sealed class DropParentlessClientSpansSampler(Sampler inner) : Sampler
{
    private static readonly SamplingResult Drop = new(SamplingDecision.Drop);

    public override SamplingResult ShouldSample(in SamplingParameters samplingParameters) =>
        samplingParameters.Kind == ActivityKind.Client && samplingParameters.ParentContext.TraceId == default
            ? Drop
            : inner.ShouldSample(samplingParameters);
}
