using eShopMonolith.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;

namespace eShopMonolith.Web.ErrorHandling;

/// <summary>
/// Status code, log level and page for an unhandled exception, logged exactly once – here. An escaped
/// <see cref="DomainException"/>: 400, Warning, its (safe) message. Anything else: 500, Error, a generic page, never
/// the exception text. A request cancelled by the client never gets here (the middleware answers 499).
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
