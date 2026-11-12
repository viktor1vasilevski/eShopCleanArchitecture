using System.Data.SqlTypes;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.Tests.Primitives;

public sealed class EntityTests
{
    private sealed class TestEntity : Entity;

    [Fact]
    public void New_entity_has_an_id_before_it_is_saved()
    {
        var entity = new TestEntity();

        Assert.NotEqual(Guid.Empty, entity.Id);
    }

    [Fact]
    public void Ids_of_new_entities_are_in_creation_order_for_sql_server()
    {
        var first = new TestEntity();
        var second = new TestEntity();

        Assert.True(new SqlGuid(first.Id).CompareTo(new SqlGuid(second.Id)) < 0);
    }

    [Fact]
    public void Each_entity_gets_its_own_id()
    {
        var first = new TestEntity();
        var second = new TestEntity();

        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void Audit_timestamps_are_empty_until_the_persistence_layer_sets_them()
    {
        var entity = new TestEntity();

        Assert.Equal(default, entity.CreatedAtUtc);
        Assert.Null(entity.UpdatedAtUtc);
    }
}
