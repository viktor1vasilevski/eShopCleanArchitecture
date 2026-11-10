using System.Collections.Concurrent;
using System.Diagnostics;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>
/// Listens to one <see cref="ActivitySource"/> and keeps the spans that ended – what an OpenTelemetry exporter would get.
/// The source is static and tests run in parallel, so it only keeps spans started on this test's async flow
/// (their trace id is the one of the test's own root activity).
/// </summary>
public sealed class ActivityCollector : IDisposable
{
    private readonly ActivityListener _listener;
    private readonly Activity _root;
    private readonly ConcurrentQueue<Activity> _stopped = new();

    public ActivityCollector(string sourceName)
    {
        // A root activity of our own: every span the code under test starts becomes its child (same trace id).
        _root = new Activity("test-root").SetIdFormat(ActivityIdFormat.W3C).Start();
        var traceId = _root.TraceId;

        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == sourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.TraceId == traceId)
                    _stopped.Enqueue(activity);
            },
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public IReadOnlyList<Activity> Stopped => [.. _stopped];

    public void Dispose()
    {
        _listener.Dispose();
        _root.Stop();
    }
}
