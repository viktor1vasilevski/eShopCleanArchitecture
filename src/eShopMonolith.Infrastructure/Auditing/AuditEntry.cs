using System.Diagnostics;
using System.Text.Json;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Activity;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Infrastructure.Auditing;

/// <summary>
/// Who changed what, when, through which door; written in the <b>same</b> <c>SaveChanges</c> as the change. Not a
/// domain entity: it describes the persistence of the others and is never changed (except <see cref="ActorUserId"/>,
/// set to <c>NULL</c> by the database when that account is deleted).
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

    /// <summary><c>null</c> for a visitor, the system, or an account deleted since.</summary>
    public string? ActorUserId { get; private set; }

    public AuditActorKind ActorKind { get; private init; }
    public AuditChannel Channel { get; private init; }
    public AuditAction Action { get; private init; }

    /// <summary>The entity's class name, e.g. "Product".</summary>
    public string EntityType { get; private init; } = null!;

    public Guid EntityId { get; private init; }

    /// <summary>JSON of <see cref="AuditChange"/>; <c>null</c> when there are none to list.</summary>
    public string? Changes { get; private init; }

    /// <summary>The <c>OperationId</c> in Application Insights.</summary>
    public string? TraceId { get; private init; }

    // For EF Core only.
    private AuditEntry() { }

    public static AuditEntry Create(
        AuditAction action, string entityType, Guid entityId, IReadOnlyCollection<AuditChange> changes, ICurrentUser actor, DateTime utcNow) =>
        Create(action, entityType, entityId, changes, actor.UserId, actor.ActorKind, actor.Channel, utcNow);

    /// <summary>For a signed-out visitor whose token proved who they are (a password reset).</summary>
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
