using System.Diagnostics.CodeAnalysis;

namespace eShopMonolith.IntegrationTests.Infrastructure;

/// <summary>
/// Tests that measure real time. xUnit runs a collection with parallelization disabled on its own, after all the
/// parallel ones, so the web apps and containers starting next to them do not steal their threads (Phase 23: on the
/// 2-core build agent a retry due after 100 ms came after 900 ms while the other tests started).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
    Justification = "xUnit's convention: a collection definition is named ...Collection.")]
public sealed class RealClockCollection
{
    public const string Name = "RealClock";
}
