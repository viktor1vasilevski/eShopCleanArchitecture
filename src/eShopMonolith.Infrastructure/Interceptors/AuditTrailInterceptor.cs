using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Activity;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace eShopMonolith.Infrastructure.Interceptors;

/// <summary>
/// Writes the audit trail: just before EF Core saves, one <see cref="AuditEntry"/> per added, changed or deleted entity
/// is added to the same <c>SaveChanges</c> – so it is in the same transaction as the change, and no service has to
/// remember it. Runs after <see cref="AuditInterceptor"/> (the timestamps), which is registered first.
/// <para>
/// It sees what goes through the change tracker. It does <b>not</b> see bulk SQL (<c>ExecuteDelete</c>, the outbox
/// claim) or what the database cascades on its own (an account deletion's reviews and basket), and nothing Identity
/// saves (<c>AppUser</c> is not an <see cref="Entity"/>) – those are written as explicit security events.
/// </para>
/// </summary>
internal sealed class AuditTrailInterceptor(ICurrentUser currentUser, TimeProvider timeProvider) : SaveChangesInterceptor
{
    /// <summary>Technical or high-churn rows: every e-mail sent and every "add to basket" would be an audit entry.</summary>
    private static readonly HashSet<Type> NotAudited = [typeof(OutboxMessage), typeof(Basket), typeof(BasketItem)];

    /// <summary>Changed on every save or by the database; they say nothing about what the user changed.</summary>
    private static readonly HashSet<string> NotListed = [nameof(Entity.CreatedAtUtc), nameof(Entity.UpdatedAtUtc), "RowVersion"];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Record(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Record(DbContext? context)
    {
        if (context is null)
            return;

        var entities = context.ChangeTracker.Entries<Entity>()
            .Where(e => !NotAudited.Contains(e.Metadata.ClrType))
            .ToList();
        if (entities.Count == 0)
            return;

        var ownedChanges = OwnedChangesByOwner(context.ChangeTracker, entities);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var audit = new List<AuditEntry>();

        foreach (var entry in entities)
        {
            var key = (entry.Metadata.ClrType, entry.Entity.Id);
            var hasOwnedChanges = ownedChanges.TryGetValue(key, out var owned);
            AuditAction? action = entry.State switch
            {
                EntityState.Added => AuditAction.Added,
                EntityState.Deleted => AuditAction.Deleted,
                EntityState.Modified => AuditAction.Modified,
                // Only a value object was replaced: EF keeps the owner Unchanged, but for the user it changed.
                EntityState.Unchanged when hasOwnedChanges => AuditAction.Modified,
                _ => null,
            };
            if (action is not { } act)
                continue;

            List<AuditChange> changes = act == AuditAction.Modified ? [.. ScalarChanges(entry), .. owned ?? []] : [];
            // Marked modified, but nothing a user would call a change (e.g. only the timestamps).
            if (act == AuditAction.Modified && changes.Count == 0)
                continue;

            audit.Add(AuditEntry.Create(act, entry.Metadata.ClrType.Name, entry.Entity.Id, changes, currentUser, now));
        }

        context.AddRange(audit);
    }

    private static IEnumerable<AuditChange> ScalarChanges(EntityEntry entry) =>
        entry.Properties
            .Where(p => p.IsModified && !NotListed.Contains(p.Metadata.Name))
            .Select(p => AuditAllowList.Change(entry.Metadata.ClrType, p.Metadata.Name, p.OriginalValue, p.CurrentValue));

    /// <summary>
    /// Value objects are owned types, tracked as entries of their own. A change replaces the instance, so EF sees the old
    /// one <c>Deleted</c> and the new one <c>Added</c> (or the entry <c>Modified</c>); setting an optional one (the
    /// image) is only <c>Added</c>, removing it only <c>Deleted</c>. Each pair becomes one change of the owner's
    /// property – unless both sides hold the same values (an equal instance was set again).
    /// </summary>
    private static Dictionary<(Type, Guid), List<AuditChange>> OwnedChangesByOwner(ChangeTracker tracker, List<EntityEntry<Entity>> owners)
    {
        var known = owners.Select(e => (e.Metadata.ClrType, e.Entity.Id)).ToHashSet();
        var slots = new Dictionary<(Type OwnerType, Guid OwnerId, string Navigation), (EntityEntry? Before, EntityEntry? After)>();

        foreach (var entry in tracker.Entries().Where(e => e.Metadata.IsOwned() && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            var ownership = entry.Metadata.FindOwnership();
            if (ownership?.PrincipalToDependent is not { } navigation
                || entry.Property(ownership.Properties[0].Name).CurrentValue is not Guid ownerId)
            {
                continue;
            }

            var ownerType = ownership.PrincipalEntityType.ClrType;
            if (!known.Contains((ownerType, ownerId)))
                continue; // nested in another owned type, or the owner is not audited

            var key = (ownerType, ownerId, navigation.Name);
            slots.TryGetValue(key, out var slot);
            slots[key] = entry.State switch
            {
                EntityState.Deleted => slot with { Before = entry },
                EntityState.Added => slot with { After = entry },
                _ => (entry, entry), // Modified: the original values before, the current ones after
            };
        }

        var result = new Dictionary<(Type, Guid), List<AuditChange>>();
        foreach (var ((ownerType, ownerId, navigation), (before, after)) in slots)
        {
            var from = Values(before, original: true);
            var to = Values(after, original: false);
            if (from.SequenceEqual(to))
                continue;

            // A one-value value object (Price, Stock, a name) can show its value; a bigger one (an address) only its name.
            var change = Math.Max(from.Length, to.Length) == 1
                ? AuditAllowList.Change(ownerType, navigation, from.FirstOrDefault(), to.FirstOrDefault())
                : new AuditChange(navigation);

            if (!result.TryGetValue((ownerType, ownerId), out var list))
                result[(ownerType, ownerId)] = list = [];
            list.Add(change);
        }

        return result;
    }

    /// <summary>The value object's own values (not the key it shares with its owner).</summary>
    private static object?[] Values(EntityEntry? entry, bool original) =>
        entry is null
            ? []
            : [.. entry.Properties.Where(p => !p.Metadata.IsPrimaryKey()).Select(p => original ? p.OriginalValue : p.CurrentValue)];

    /// <summary>
    /// A failed save must not leave its audit entries behind in the change tracker: a later, successful save of the
    /// same context would write them – entries for a change that never happened. Called by <c>AppDbContext</c> from
    /// its <c>SaveChangesFailed</c> <b>event</b>, not from this interceptor's <c>SaveChangesFailed</c>: EF Core does not
    /// call the interceptor for a concurrency conflict (measured – the most common failure here), the event it raises
    /// for every failure.
    /// </summary>
    public static void Forget(DbContext context)
    {
        foreach (var entry in context.ChangeTracker.Entries<AuditEntry>().Where(e => e.State == EntityState.Added).ToList())
            entry.State = EntityState.Detached;
    }
}
