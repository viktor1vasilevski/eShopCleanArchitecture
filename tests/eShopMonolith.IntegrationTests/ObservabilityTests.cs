using System.Diagnostics;
using eShopMonolith.Web.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// The OpenTelemetry wiring of the host. No containers needed: these build the telemetry part of the DI container on
/// its own. That telemetry really arrives in Application Insights is checked by hand (docs/azure-setup.md).
/// </summary>
public sealed class ObservabilityTests
{
    private static readonly ActivityContext RemoteParent =
        new(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded);

    [Theory]
    [InlineData(ActivityKind.Client, false, SamplingDecision.Drop)]             // the outbox poll query: noise
    [InlineData(ActivityKind.Client, true, SamplingDecision.RecordAndSample)]   // a query inside a request: kept
    [InlineData(ActivityKind.Server, false, SamplingDecision.RecordAndSample)]  // an incoming request: kept
    [InlineData(ActivityKind.Internal, false, SamplingDecision.RecordAndSample)] // Outbox.ProcessDue: kept
    public void Sampler_drops_only_client_spans_without_a_parent(ActivityKind kind, bool hasParent, SamplingDecision expected)
    {
        var sampler = new DropParentlessClientSpansSampler(new AlwaysOnSampler());
        var parameters = new SamplingParameters(
            hasParent ? RemoteParent : default, ActivityTraceId.CreateRandom(), "span", kind);

        Assert.Equal(expected, sampler.ShouldSample(parameters).Decision);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("http://localhost:4317", null)]
    // A syntactically valid connection string (all zeros), not a real resource: nothing is sent while building.
    [InlineData(null, "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=https://localhost/")]
    public void Host_starts_with_any_exporter_configuration(string? otlpEndpoint, string? appInsights)
    {
        using var provider = BuildProvider(new Dictionary<string, string?>
        {
            [ObservabilityExtensions.OtlpEndpointKey] = otlpEndpoint,
            [ObservabilityExtensions.AppInsightsConnectionStringKey] = appInsights,
        });

        Assert.NotNull(provider.GetService<TracerProvider>());
        Assert.NotNull(provider.GetService<MeterProvider>());
    }

    [Fact]
    public void An_invalid_sampling_ratio_stops_the_start()
    {
        Assert.Throws<InvalidOperationException>(() =>
            BuildProvider(new Dictionary<string, string?> { ["Observability:SamplingRatio"] = "1.5" }));
    }

    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddObservability(configuration);
        return services.BuildServiceProvider();
    }
}
