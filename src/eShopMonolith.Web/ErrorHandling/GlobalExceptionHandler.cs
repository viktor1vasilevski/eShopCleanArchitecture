using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Infrastructure.Context;
using Microsoft.AspNetCore.Diagnostics;

namespace eShopMonolith.Web.ErrorHandling;

/// <summary>
/// Status code and log level for an unhandled exception, logged exactly once – here; <see cref="ErrorPages"/> shows the page.
/// An escaped <see cref="DomainException"/>: 400, Warning. The free database is used up: 503, Warning – the shop is closed,
/// not broken. Anything else: 500, Error. A request cancelled by the client never gets here (the middleware answers 499).
/// </summary>
internal sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var method = httpContext.Request.Method;
        // No query string: it may contain search terms.
        var path = httpContext.Request.Path.Value ?? string.Empty;

        switch (exception)
        {
            case DomainException domainException:
                LogDomainExceptionEscaped(domainException, domainException.Code, method, path);
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                break;

            case var _ when FreeDatabase.IsUsedUp(exception):
                LogShopPaused(method, path);
                httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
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

    // Without the exception: Azure's text would be repeated for every visitor until the 1st.
    [LoggerMessage(Level = LogLevel.Warning,
        Message = "The free database is used up until the next month; {Method} {Path} was answered with 503.")]
    private partial void LogShopPaused(string method, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception in {Method} {Path}.")]
    private partial void LogUnhandledException(Exception exception, string method, string path);
}
