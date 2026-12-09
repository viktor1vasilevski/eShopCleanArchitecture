using eShopMonolith.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace eShopMonolith.Infrastructure.Interceptors;

/// <summary>Fills the timestamps, whose setters the domain keeps private, just before EF Core saves.</summary>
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
    /// Replacing a value object (<c>Category.Rename</c>) changes only the owned entry; the owner stays Unchanged. It is
    /// still a change of the owner.
    /// </summary>
    private static bool HasChangedOwnedValue(EntityEntry entry) =>
        entry.References.Any(reference =>
            reference.TargetEntry is { } target
            && target.Metadata.IsOwned()
            && target.State is EntityState.Added or EntityState.Modified);
}
