using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>
/// Does what the persistence layer does on save: sets <see cref="Entity.CreatedAtUtc"/>. Domain code never sets it,
/// so the setter is private and a test reaches it through reflection.
/// </summary>
internal static class EntityTimestamps
{
    public static T CreatedAt<T>(this T entity, DateTime utc) where T : Entity
    {
        typeof(Entity).GetProperty(nameof(Entity.CreatedAtUtc))!.SetValue(entity, utc);
        return entity;
    }
}
