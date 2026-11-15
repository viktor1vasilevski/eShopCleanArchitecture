using System.Data.Common;
using System.Runtime.CompilerServices;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace eShopMonolith.Infrastructure.Interceptors;

/// <summary>
/// Wakes the background work (<see cref="OutboxSignal"/>) when a save that added outbox messages is <b>committed</b> –
/// not before: an uncommitted row is locked, the claim would skip it (READPAST) and the e-mail would wait for a sweep.
/// <list type="bullet">
/// <item>A plain <c>SaveChanges</c> commits its own transaction (or runs one statement without one): signal when it
/// is saved and no transaction of the caller is still open.</item>
/// <item>Inside the caller's transaction (registration: user + customer + e-mail): signal when that transaction is
/// committed.</item>
/// </list>
/// A failed save leaves its mark behind; the worst case is one extra, harmless signal after a later save of the same
/// context. That is simpler and safer than forgetting a real one (a retried save does not run <c>SavingChanges</c> again).
/// </summary>
internal sealed class OutboxSignalInterceptor(OutboxSignal signal) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private static readonly object Marker = new();

    /// <summary>Contexts that saved outbox messages not committed yet. Weak: a disposed context disappears by itself.</summary>
    private readonly ConditionalWeakTable<DbContext, object> _pending = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        MarkIfAddsOutboxMessages(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        MarkIfAddsOutboxMessages(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        SignalIfCommitted(eventData.Context);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        SignalIfCommitted(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
        Signal(eventData.Context);

    public Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Signal(eventData.Context);
        return Task.CompletedTask;
    }

    private void MarkIfAddsOutboxMessages(DbContext? context)
    {
        if (context is not null && context.ChangeTracker.Entries<OutboxMessage>().Any(e => e.State == EntityState.Added))
            _pending.AddOrUpdate(context, Marker);
    }

    /// <summary>After the save: committed already, unless the caller's own transaction is still open.</summary>
    private void SignalIfCommitted(DbContext? context)
    {
        if (context is not null && context.Database.CurrentTransaction is null)
            Signal(context);
    }

    private void Signal(DbContext? context)
    {
        if (context is not null && _pending.Remove(context))
            signal.Notify();
    }
}
