using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Auditing;

/// <summary>Deletes audit entries older than the retention, straight in the database, a batch at a time.</summary>
internal sealed class AuditTrailCleanup(AppDbContext db)
{
    /// <summary>Rows per DELETE, so one statement never holds many locks at once (like the outbox retention).</summary>
    public const int BatchSize = 1000;

    public async Task<int> DeleteOlderThanAsync(DateTime cutoffUtc, CancellationToken cancellationToken = default)
    {
        var total = 0;
        int deleted;
        do
        {
            deleted = await db.Set<AuditEntry>()
                .Where(e => e.OccurredAtUtc < cutoffUtc)
                .OrderBy(e => e.OccurredAtUtc)
                .Take(BatchSize)
                .ExecuteDeleteAsync(cancellationToken);
            total += deleted;
        }
        while (deleted == BatchSize);

        return total;
    }
}
