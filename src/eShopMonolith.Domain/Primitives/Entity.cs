namespace eShopMonolith.Domain.Primitives;

/// <summary>An identity plus audit timestamps. No aggregates in this project, so this is the only base.</summary>
public abstract class Entity
{
    /// <summary>Generated in the domain, so an entity has its identity before it is saved.</summary>
    public Guid Id { get; private init; } = SequentialGuid.New();

    /// <summary>Set by the persistence layer, never by domain code.</summary>
    public DateTime CreatedAtUtc { get; private set; }

    /// <summary><c>null</c> if never changed. Set by the persistence layer.</summary>
    public DateTime? UpdatedAtUtc { get; private set; }
}
