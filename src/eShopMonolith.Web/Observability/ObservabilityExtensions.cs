using Azure.Identity;
using Azure.Monitor.OpenTelemetry.Exporter;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Web.Options;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace eShopMonolith.Web.Observability;

/// <summary>
/// OpenTelemetry: the app is instrumented <b>once</b> (traces, metrics, logs); where the data goes is configuration.
/// <list type="bullet">
/// <item><c>APPLICATIONINSIGHTS_CONNECTION_STRING</c> set (Azure, by Bicep) → Azure Monitor / Application Insights,
/// signed in with the managed identity (no key).</item>
/// <item><c>OTEL_EXPORTER_OTLP_ENDPOINT</c> set (locally, optional) → any OTLP backend, e.g. the Aspire Dashboard.</item>
/// <item>Neither (tests, a plain local run) → nothing is exported; the instrumentation costs next to nothing.</item>
/// </list>
/// Lives in Web, the composition root: observability is a concern of the host process, like logging configuration.
/// </summary>
public static class ObservabilityExtensions
{
    public const string AppInsightsConnectionStringKey = "APPLICATIONINSIGHTS_CONNECTION_STRING";
    public const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    public static IServiceCollection AddObservability(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(ObservabilityOptions.SectionName).Get<ObservabilityOptions>() ?? new ObservabilityOptions();
        if (options.SamplingRatio is < 0 or > 1)
            throw new InvalidOperationException($"{ObservabilityOptions.SectionName}:SamplingRatio must be between 0 and 1.");

        // Spans of the Azure SDK (Blob Storage, Key Vault, e-mail) are still opt-in ("experimental") in the SDK.
        AppContext.SetSwitch("Azure.Experimental.EnableActivitySource", true);

        var builder = services.AddOpenTelemetry()
            // service.name: how the app is called in every tool (Application Insights: "cloud role name").
            .ConfigureResource(resource => resource.AddService(ShopTelemetry.Name))
            .WithTracing(tracing => tracing
                .SetSampler(new DropParentlessClientSpansSampler(
                    new ParentBasedSampler(new TraceIdRatioBasedSampler(options.SamplingRatio))))
                .AddSource(ShopTelemetry.Name)
                .AddSource("Azure.*")
                .AddAspNetCoreInstrumentation(aspNetCore => aspNetCore.Filter = IsWorthTracing)
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation())
            .WithMetrics(metrics => metrics
                .AddMeter(ShopTelemetry.Name)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation())
            // ILogger entries become OpenTelemetry log records: they carry the trace id of the request they belong to.
            .WithLogging();

        var appInsights = configuration[AppInsightsConnectionStringKey];
        if (!string.IsNullOrWhiteSpace(appInsights))
        {
            builder.UseAzureMonitorExporter(azureMonitor =>
            {
                azureMonitor.ConnectionString = appInsights;
                // Entra ID instead of the key in the connection string: Application Insights has local auth off.
                azureMonitor.Credential = new DefaultAzureCredential();
            });
        }

        if (!string.IsNullOrWhiteSpace(configuration[OtlpEndpointKey]))
            builder.UseOtlpExporter(); // reads OTEL_EXPORTER_OTLP_ENDPOINT / _PROTOCOL itself

        return services;
    }

    /// <summary>Health probes (every few seconds from App Service) and static files would be most of the traces – and cost.</summary>
    private static bool IsWorthTracing(HttpContext context)
    {
        var path = context.Request.Path;
        return !(path.StartsWithSegments("/health")
            || path.StartsWithSegments("/css")
            || path.StartsWithSegments("/js")
            || path.StartsWithSegments("/lib")
            || path.StartsWithSegments("/favicon.ico"));
    }
}
