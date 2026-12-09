using System.Diagnostics.Metrics;
using eShopMonolith.Application.Diagnostics;

namespace eShopMonolith.Infrastructure.Background;

/// <summary>
/// When somebody other than the background work last opened a connection: then the database is awake anyway and the
/// background work may use it too. In memory only.
/// </summary>
internal sealed class DatabaseActivity
{
    /// <summary>Values of the <c>source</c> tag of <c>shop.database.connections</c>.</summary>
    public const string Foreground = "foreground";
    public const string Background = "background";

    public const string ConnectionsInstrument = "shop.database.connections";

    /// <summary>Flows into everything the marked code awaits; code that marks it does not change its caller's flow.</summary>
    private static readonly AsyncLocal<bool> InBackground = new();

    private readonly TimeProvider _timeProvider;
    private readonly Counter<long> _connections;

    /// <summary>UTC ticks of the last foreground use; 0 = none since the app started.</summary>
    private long _lastUsedTicks;

    public DatabaseActivity(TimeProvider timeProvider, IMeterFactory meterFactory)
    {
        _timeProvider = timeProvider;
        // Shows how often the background work itself opens a connection: on a quiet day, zero.
        _connections = meterFactory.Create(ShopTelemetry.Name).CreateCounter<long>(
            ConnectionsInstrument, unit: "{connection}",
            description: "Database connections opened, by source (foreground = requests and start-up, background = the background work).");
    }

    public DateTime? LastUsedUtc
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastUsedTicks);
            return ticks == 0 ? null : new DateTime(ticks, DateTimeKind.Utc);
        }
    }

    public bool WasUsedSince(DateTime utc) => LastUsedUtc is { } last && last >= utc;

    /// <summary>Connections opened in this async flow (and everything it awaits) no longer count.</summary>
    public static void MarkCurrentFlowAsBackground() => InBackground.Value = true;

    public void ConnectionOpened()
    {
        var background = InBackground.Value;
        _connections.Add(1, new KeyValuePair<string, object?>("source", background ? Background : Foreground));
        if (!background)
            Interlocked.Exchange(ref _lastUsedTicks, _timeProvider.GetUtcNow().UtcTicks);
    }
}
