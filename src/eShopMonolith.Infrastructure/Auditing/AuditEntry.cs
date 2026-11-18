using System.Diagnostics;
using System.Text.Json;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Activity;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Infrastructure.Auditing;

/// <summary>
/// One row of the audit trail: who changed what, when, through which door. Written in the <b>same</b> <c>SaveChanges</c>
/// as the change it describes (by <see cref="Interceptors.AuditTrailInterceptor"/>, or by code for the security events Identity
/// saves), so a change and its record exist together or not at all.
/// <para>
/// Not a domain entity: it describes the persistence of the others, and it is never changed after it is written –
/// except by the database, which sets <see cref="ActorUserId"/> to <c>NULL</c> when that account is deleted.
/// </para>
/// </summary>
internal sealed class AuditEntry
{
    public const int EntityTypeMaxLength = 100;
    public const int ChangesMaxLength = 4000;
    public const int TraceIdMaxLength = 32;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public Guid Id { get; private init; } = SequentialGuid.New();
    public DateTime OccurredAtUtc { get; private init; }

    /// <summary>The Identity user who acted; <c>null</c> for a visitor, the system, or an account deleted since.</summary>
    public string? ActorUserId { get; private set; }

    public AuditActorKind ActorKind { get; private init; }
    public AuditChannel Channel { get; private init; }
    public AuditAction Action { get; private init; }

    /// <summary>The entity's class name, e.g. "Product".</summary>
    public string EntityType { get; private init; } = null!;

    public Guid EntityId { get; private init; }

    /// <summary>The changed properties as JSON (<see cref="AuditChange"/>), or <c>null</c> when there are none to list.</summary>
    public string? Changes { get; private init; }

    /// <summary>The request's W3C trace id (the <c>OperationId</c> in Application Insights), if there was one.</summary>
    public string? TraceId { get; private init; }

    // For EF Core only.
    private AuditEntry() { }

    /// <summary>An entry made by whoever is acting now (<paramref name="actor"/>).</summary>
    public static AuditEntry Create(
        AuditAction action, string entityType, Guid entityId, IReadOnlyCollection<AuditChange> changes, ICurrentUser actor, DateTime utcNow) =>
        Create(action, entityType, entityId, changes, actor.UserId, actor.ActorKind, actor.Channel, utcNow);

    /// <summary>
    /// An entry with an explicit actor – e.g. a password reset: the visitor is not signed in, but the token proved who
    /// they are.
    /// </summary>
    public static AuditEntry Create(
        AuditAction action, string entityType, Guid entityId, IReadOnlyCollection<AuditChange> changes,
        string? actorUserId, AuditActorKind actorKind, AuditChannel channel, DateTime utcNow)
    {
        var json = changes.Count == 0 ? null : JsonSerializer.Serialize(changes, JsonOptions);
        if (json is { Length: > ChangesMaxLength })
            // Never lose the entry because it lists a lot: keep the property names only.
            json = JsonSerializer.Serialize(changes.Select(c => new AuditChange(c.Property)), JsonOptions);

        var traceId = Activity.Current?.TraceId;
        return new AuditEntry
        {
            OccurredAtUtc = utcNow,
            ActorUserId = actorUserId,
            ActorKind = actorKind,
            Channel = channel,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Changes = json,
            TraceId = traceId is { } id && id != default ? id.ToHexString() : null,
        };
    }

    public IReadOnlyList<AuditChange> ReadChanges() => ReadChanges(Changes);

    public static IReadOnlyList<AuditChange> ReadChanges(string? json) =>
        json is null ? [] : JsonSerializer.Deserialize<List<AuditChange>>(json, JsonOptions) ?? [];
}
