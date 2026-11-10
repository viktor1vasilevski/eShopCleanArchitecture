using System.Diagnostics;
using eShopMonolith.Application.Diagnostics;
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
    [InlineData(null, AppInsightsTestConnectionString)]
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

    [Theory]
    [InlineData(null)]
    [InlineData(AppInsightsTestConnectionString)]
    public void Parentless_client_spans_are_dropped_with_every_exporter(string? appInsights)
    {
        // Found in Azure (run #278): with the Azure Monitor exporter the outbox poll query was recorded every 5 s.
        // An exporter must never replace our sampler.
        using var provider = BuildProvider(new Dictionary<string, string?>
        {
            [ObservabilityExtensions.AppInsightsConnectionStringKey] = appInsights,
        });
        provider.GetRequiredService<TracerProvider>();
        var previous = Activity.Current;
        Activity.Current = null; // a background loop: no request around it

        try
        {
            // Each span ends before the next starts, as in the real loop (a dropped span still becomes
            // Activity.Current while it is open, and would be the parent of the next one).
            using (var poll = ShopTelemetry.ActivitySource.StartActivity("poll", ActivityKind.Client))
                Assert.False(poll?.Recorded ?? false);

            using (var checkout = ShopTelemetry.ActivitySource.StartActivity("Checkout"))
                Assert.True(checkout?.Recorded);
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    // A syntactically valid connection string (all zeros), not a real resource: nothing is sent in these tests.
    private const string AppInsightsTestConnectionString =
        "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=https://localhost/";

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
