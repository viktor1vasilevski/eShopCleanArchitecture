using eShopMonolith.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;

namespace eShopMonolith.Web.ErrorHandling;

/// <summary>
/// The one place that decides what happens with an exception nobody handled: its status code, its log level and
/// what the user sees. Expected failures never get here – they are a failed <c>Result</c>.
/// <list type="bullet">
/// <item><b>Escaped <see cref="DomainException"/></b>: 400, <i>Warning</i>, the domain message on the page. Its message
/// is safe to show; the bug is that the service did not turn it into a <c>Result</c> (<c>DomainResult</c>).</item>
/// <item><b>Anything else</b>: 500, <i>Error</i>, a generic page. Never the exception text (it can leak internals).</item>
/// </list>
/// A request <b>cancelled by the client</b> (closed tab) never gets here: since .NET 8 the exception handler middleware
/// itself answers 499 and logs it at <i>Debug</i> without calling any handler (covered by a test).
/// <para>
/// Returning <c>false</c> lets the middleware render the page (<c>/Home/Error</c>) with the status code set here.
/// The middleware's own logging is switched off (<see cref="ErrorHandlingExtensions"/>), so every exception is logged
/// exactly once – here.
/// </para>
/// </summary>
internal sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var method = httpContext.Request.Method;
        // By now the middleware has already pointed Request.Path at /Home/Error; the feature keeps the original path.
        // No query string: it may contain search terms.
        var path = httpContext.Features.Get<IExceptionHandlerPathFeature>()?.Path ?? httpContext.Request.Path.Value ?? string.Empty;

        switch (exception)
        {
            case DomainException domainException:
                LogDomainExceptionEscaped(domainException, domainException.Code, method, path);
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                break;

            default:
                LogUnhandledException(exception, method, path);
                httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
                break;
        }

        return ValueTask.FromResult(false);
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Domain rule {Code} was broken in {Method} {Path} and not turned into a Result; shown to the user as 400.")]
    private partial void LogDomainExceptionEscaped(Exception exception, string code, string method, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception in {Method} {Path}.")]
    private partial void LogUnhandledException(Exception exception, string method, string path);
}
