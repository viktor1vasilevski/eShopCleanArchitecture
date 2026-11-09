namespace eShopMonolith.Domain.Primitives;

/// <summary>
/// Base class for every entity. There are no aggregates in this project, so this is the only base:
/// an identity plus audit timestamps. Behaviour and invariants live in the derived entity.
/// </summary>
public abstract class Entity
{
    /// <summary>
    /// Generated in the domain, so an entity has its identity before it is saved.
    /// Version 7 GUIDs are time-ordered, which keeps SQL Server's clustered index from fragmenting.
    /// </summary>
    public Guid Id { get; private init; } = Guid.CreateVersion7();

    /// <summary>When the row was first saved (UTC). Set by the persistence layer, never by domain code.</summary>
    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>When the row was last changed (UTC), or <c>null</c> if it never was. Set by the persistence layer.</summary>
    public DateTime? UpdatedAtUtc { get; private set; }
}
