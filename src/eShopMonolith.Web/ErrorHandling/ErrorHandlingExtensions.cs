namespace eShopMonolith.Web.ErrorHandling;

public static class ErrorHandlingExtensions
{
    public static IServiceCollection AddErrorHandling(this IServiceCollection services) =>
        services.AddExceptionHandler<GlobalExceptionHandler>();

    /// <summary>The middleware's own log entry is suppressed: the handler already logged it, at the right level.</summary>
    public static IApplicationBuilder UseErrorHandling(this IApplicationBuilder app) =>
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            ExceptionHandler = ErrorPages.ShowAsync,
            SuppressDiagnosticsCallback = _ => true,
        });
}
