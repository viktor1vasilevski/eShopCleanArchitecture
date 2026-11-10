namespace eShopMonolith.Web.Models;

/// <summary>The error page after an unhandled exception (see <c>GlobalExceptionHandler</c>).</summary>
public sealed class ErrorViewModel
{
    public required int StatusCode { get; init; }

    public required string Title { get; init; }

    /// <summary>Safe to show: a generic text, or the message of an escaped domain rule. Never exception internals.</summary>
    public required string Message { get; init; }

    /// <summary>The W3C trace id of the failed request: the same id the log entry (and later the trace) carries.</summary>
    public string? TraceId { get; init; }

    public bool ShowTraceId => !string.IsNullOrEmpty(TraceId);
}
