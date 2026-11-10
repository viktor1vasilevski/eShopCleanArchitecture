using System.Diagnostics.Metrics;
using eShopMonolith.Application.Diagnostics;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>
/// A meter factory of its own per test: the meters it creates are scoped to it, so a <c>MetricCollector</c> created
/// with <see cref="Metrics"/>'s factory sees only this test's measurements, even with tests running in parallel.
/// </summary>
public sealed class TestMeterFactory : IMeterFactory
{
    private readonly List<Meter> _meters = [];

    public TestMeterFactory() => Metrics = new ShopMetrics(this);

    /// <summary>The metrics the service under test writes to.</summary>
    public ShopMetrics Metrics { get; }

    public Meter Create(MeterOptions options)
    {
        var meter = new Meter(options.Name, options.Version, options.Tags, scope: this);
        _meters.Add(meter);
        return meter;
    }

    public void Dispose()
    {
        foreach (var meter in _meters)
            meter.Dispose();
    }
}
