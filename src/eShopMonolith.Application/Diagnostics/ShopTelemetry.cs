using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace eShopMonolith.Application.Diagnostics;

/// <summary>
/// The shop's own telemetry names. Only <c>System.Diagnostics</c> types – part of .NET, not OpenTelemetry – so
/// Application stays free of vendor packages; the host (Web) decides where traces and metrics are exported to.
/// </summary>
public static class ShopTelemetry
{
    /// <summary>Name of the <see cref="System.Diagnostics.ActivitySource"/> and the <see cref="Meter"/>.</summary>
    public const string Name = "eShopMonolith";

    /// <summary>
    /// Spans of the use cases worth seeing on their own (checkout, outbox). Static is fine: an
    /// <see cref="System.Diagnostics.ActivitySource"/> only creates spans while someone listens.
    /// </summary>
    public static readonly ActivitySource ActivitySource = new(Name);

    /// <summary>Attribute names (OpenTelemetry convention: lower case, dot separated, own prefix).</summary>
    public static class Tags
    {
        public const string OrderId = "shop.order.id";
        public const string OrderLines = "shop.order.lines";
        public const string OrderStatus = "shop.order.status";
        public const string ChangedBy = "shop.order.changed_by";
        public const string ErrorCode = "shop.error.code";
        public const string MessageId = "shop.outbox.message.id";
        public const string MessageType = "shop.outbox.message.type";
        public const string Outcome = "shop.outbox.outcome";
        public const string BatchSize = "shop.outbox.batch_size";
    }

    /// <summary>A failed <c>Result</c> is not an exception: mark the span as an error and record the code.</summary>
    public static void RecordFailure(this Activity? activity, string errorCode)
    {
        activity?.SetStatus(ActivityStatusCode.Error, errorCode);
        activity?.SetTag(Tags.ErrorCode, errorCode);
    }
}
