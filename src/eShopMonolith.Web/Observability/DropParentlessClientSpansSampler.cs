using System.Diagnostics;
using OpenTelemetry.Trace;

namespace eShopMonolith.Web.Observability;

/// <summary>
/// Drops a <b>client</b> span (a database query, an outgoing HTTP call) that has <b>no parent</b>: a call that does not
/// belong to any request or use case. In this app that is mostly the outbox poll, a SQL query every few seconds that
/// usually finds nothing – thousands of one-span traces a day, all noise and cost. When the outbox does have work, its
/// <c>Outbox.ProcessDue</c> span is the parent and everything below it is kept.
/// Everything else is decided by the inner sampler (ratio based).
/// </summary>
public sealed class DropParentlessClientSpansSampler(Sampler inner) : Sampler
{
    private static readonly SamplingResult Drop = new(SamplingDecision.Drop);

    public override SamplingResult ShouldSample(in SamplingParameters samplingParameters) =>
        samplingParameters.Kind == ActivityKind.Client && samplingParameters.ParentContext.TraceId == default
            ? Drop
            : inner.ShouldSample(samplingParameters);
}
