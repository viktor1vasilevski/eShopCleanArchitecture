using eShopMonolith.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace eShopMonolith.Infrastructure.Interceptors;

/// <summary>
/// Fills <see cref="Entity.CreatedAtUtc"/> and <see cref="Entity.UpdatedAtUtc"/> just before EF Core saves.
/// The domain keeps those setters private; EF Core writes them through the change tracker.
/// </summary>
internal sealed class AuditInterceptor(TimeProvider timeProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
            return;

        var now = timeProvider.GetUtcNow().UtcDateTime;

        foreach (var entry in context.ChangeTracker.Entries<Entity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Property(e => e.CreatedAtUtc).CurrentValue = now;
            }
            else if (entry.State == EntityState.Modified || HasChangedOwnedValue(entry))
            {
                // Never let an update overwrite when the row was created.
                entry.Property(e => e.CreatedAtUtc).IsModified = false;
                entry.Property(e => e.UpdatedAtUtc).CurrentValue = now;
            }
        }
    }

    /// <summary>
    /// Value objects are owned types. Replacing one (<c>Category.Rename</c> sets a new <c>CategoryName</c>) marks only
    /// the owned entry as changed; the owner stays Unchanged. It is still a change to the owner, so audit it.
    /// (The older eShop project misses exactly this case.)
    /// </summary>
    private static bool HasChangedOwnedValue(EntityEntry entry) =>
        entry.References.Any(reference =>
            reference.TargetEntry is { } target
            && target.Metadata.IsOwned()
            && target.State is EntityState.Added or EntityState.Modified);
}
