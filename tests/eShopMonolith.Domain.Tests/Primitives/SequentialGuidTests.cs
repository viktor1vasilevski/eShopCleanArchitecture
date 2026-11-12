using System.Data.SqlTypes;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.Tests.Primitives;

/// <summary>
/// <see cref="SqlGuid"/> compares exactly like SQL Server's <c>uniqueidentifier</c>, so these tests prove the order the
/// database will see without a database.
/// </summary>
public sealed class SequentialGuidTests
{
    [Fact]
    public void Sql_server_orders_the_ids_by_creation()
    {
        // 10,000 ids take a few milliseconds: most share a millisecond (the counter) and some do not (the time).
        var created = Enumerable.Range(0, 10_000).Select(_ => SequentialGuid.New()).ToList();

        var sortedLikeSqlServer = created.OrderBy(id => new SqlGuid(id)).ToList();

        Assert.Equal(created, sortedLikeSqlServer);
    }

    [Fact]
    public void Ids_are_unique_when_made_in_parallel()
    {
        var ids = new System.Collections.Concurrent.ConcurrentBag<Guid>();

        Parallel.For(0, 20_000, _ => ids.Add(SequentialGuid.New()));

        Assert.Equal(20_000, ids.Distinct().Count());
    }

    [Fact]
    public void The_creation_order_comparer_agrees_with_sql_server_for_any_guid()
    {
        var random = Enumerable.Range(0, 1_000).Select(_ => Guid.NewGuid()).ToList();

        var byComparer = random.Order(SequentialGuid.CreationOrder).ToList();
        var bySqlServer = random.OrderBy(id => new SqlGuid(id)).ToList();

        Assert.Equal(bySqlServer, byComparer);
    }

    [Fact]
    public void A_version_7_guid_is_not_in_creation_order_for_sql_server()
    {
        // Why this class exists: v7 has the time at the front and random bytes at the end, where SQL Server looks first.
        // One minute apart, so .NET's order is certainly creation order; 20 ids, so SQL Server's random order matching
        // it by chance is practically impossible (1 in 20 factorial).
        var start = DateTimeOffset.UtcNow;
        var created = Enumerable.Range(0, 20).Select(i => Guid.CreateVersion7(start.AddMinutes(i))).ToList();

        Assert.Equal(created, created.Order().ToList());
        Assert.NotEqual(created, created.OrderBy(id => new SqlGuid(id)).ToList());
    }
}
