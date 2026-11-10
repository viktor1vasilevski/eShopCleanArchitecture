namespace eShopMonolith.Web.ErrorHandling;

public static class ErrorHandlingExtensions
{
    /// <summary>Registers <see cref="GlobalExceptionHandler"/>, the one place that classifies unhandled exceptions.</summary>
    public static IServiceCollection AddErrorHandling(this IServiceCollection services) =>
        services.AddExceptionHandler<GlobalExceptionHandler>();

    /// <summary>
    /// Catches every exception thrown later in the pipeline, lets <see cref="GlobalExceptionHandler"/> classify and
    /// log it, then re-executes <c>/Home/Error</c> to render the page. The middleware's own "unhandled exception"
    /// log entry is suppressed: the handler already logged it at the right level, and one entry per error is enough.
    /// </summary>
    public static IApplicationBuilder UseErrorHandling(this IApplicationBuilder app) =>
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            ExceptionHandlingPath = "/Home/Error",
            SuppressDiagnosticsCallback = _ => true,
        });
}
