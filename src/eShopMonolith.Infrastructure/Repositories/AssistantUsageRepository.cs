using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

internal sealed class AssistantUsageRepository(AppDbContext db) : Repository<AssistantUsage>(db), IAssistantUsageRepository
{
    public async Task<AssistantUsage?> GetForCountingAsync(Guid customerId, DateOnly day, CancellationToken cancellationToken = default)
    {
        if (Db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "A row lock lasts only until its transaction ends: count inside IUnitOfWork.ExecuteInTransactionAsync.");
        }

        await Db.Database
            .SqlQuery<Guid>($"SELECT [Id] AS [Value] FROM [Customers] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {customerId}")
            .ToListAsync(cancellationToken);

        // A query returns an entity this request already tracks with its old values, and other messages may have been
        // counted since: forget it, so the row is read again.
        if (Set.Local.FirstOrDefault(u => u.CustomerId == customerId && u.Day == day) is { } known)
            Db.Entry(known).State = EntityState.Detached;

        return await Set.FirstOrDefaultAsync(u => u.CustomerId == customerId && u.Day == day, cancellationToken);
    }
}
