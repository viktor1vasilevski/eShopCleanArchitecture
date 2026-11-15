using System.Diagnostics.Metrics;
using eShopMonolith.Application.Diagnostics;

namespace eShopMonolith.Infrastructure.Background;

/// <summary>
/// Remembers when the database was last used by somebody other than the background work – a request, a health probe.
/// Then the database is awake anyway, and the background work may use it too without waking it (Phase 18).
/// <para>
/// Fed by <c>DatabaseActivityInterceptor</c> on every opened connection: opening a connection is exactly what wakes a
/// paused serverless database and keeps it awake. Nothing is stored and no query is made.
/// </para>
/// <para>
/// The background work marks its own async flow (<see cref="MarkCurrentFlowAsBackground"/>), so its own connections do
/// not count – otherwise each sweep would allow the next one, and the database would never pause.
/// </para>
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
        // A metric, so Application Insights shows how often the background work itself opens a connection: on a quiet
        // day that should be zero.
        _connections = meterFactory.Create(ShopTelemetry.Name).CreateCounter<long>(
            ConnectionsInstrument, unit: "{connection}",
            description: "Database connections opened, by source (foreground = requests and start-up, background = the background work).");
    }

    /// <summary>The last time a connection was opened outside the background work, or <c>null</c> since the start.</summary>
    public DateTime? LastUsedUtc
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastUsedTicks);
            return ticks == 0 ? null : new DateTime(ticks, DateTimeKind.Utc);
        }
    }

    /// <summary>Whether somebody other than the background work used the database at or after <paramref name="utc"/>.</summary>
    public bool WasUsedSince(DateTime utc) => LastUsedUtc is { } last && last >= utc;

    /// <summary>
    /// From here on, connections opened in this async flow (and in everything it awaits) belong to the background work.
    /// Call it at the start of the background service's loop.
    /// </summary>
    public static void MarkCurrentFlowAsBackground() => InBackground.Value = true;

    public void ConnectionOpened()
    {
        var background = InBackground.Value;
        _connections.Add(1, new KeyValuePair<string, object?>("source", background ? Background : Foreground));
        if (!background)
            Interlocked.Exchange(ref _lastUsedTicks, _timeProvider.GetUtcNow().UtcTicks);
    }
}
