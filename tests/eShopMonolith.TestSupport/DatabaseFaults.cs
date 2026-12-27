using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace eShopMonolith.TestSupport;

/// <summary>
/// Breaks the database once, at a chosen moment. It flows with the async calls of the test that asked for it, so parallel
/// tests and the background work never see it – call the use case directly, not through an HttpClient.
/// </summary>
public sealed class DatabaseFaults : DbCommandInterceptor, IDbTransactionInterceptor, IDbConnectionInterceptor
{
    private readonly AsyncLocal<Fault?> _next = new();
    private readonly AsyncLocal<int?> _refusal = new();

    /// <summary>The commit does not happen; EF Core sees a transient error and retries.</summary>
    public Fault FailBeforeCommit() => _next.Value = new Fault(FaultMoment.BeforeCommit, null);

    /// <summary>The commit happens, but its answer is lost: EF Core sees the same transient error.</summary>
    public Fault LoseCommitAnswer() => _next.Value = new Fault(FaultMoment.AfterCommit, null);

    /// <summary>
    /// One UPDATE of this table fails for good (not an error that is retried): the first, or a later one when a use case
    /// saves the same table several times.
    /// </summary>
    public Fault FailUpdateOf(string table, int occurrence = 1) =>
        _next.Value = new Fault(FaultMoment.Update, table) { Skip = occurrence - 1 };

    /// <summary>
    /// Somebody else is faster: runs this after the use case read its rows and before its first UPDATE of this table.
    /// </summary>
    public Fault RunBeforeUpdateOf(string table, Func<Task> work) =>
        _next.Value = new Fault(FaultMoment.Update, table) { Work = work };

    /// <summary>From here on, every connection is refused with this SQL error (see <see cref="DatabaseRefusal"/>).</summary>
    public void RefuseConnections(int sqlErrorNumber) => _refusal.Value = sqlErrorNumber;

    public InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
        _refusal.Value is { } number ? throw DatabaseRefusal.Error(number) : result;

    public ValueTask<InterceptionResult> ConnectionOpeningAsync(
        DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(ConnectionOpening(connection, eventData, result));

    public ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (Fires(FaultMoment.BeforeCommit))
            throw new TimeoutException("Test: the connection broke before the commit.");

        return ValueTask.FromResult(result);
    }

    public Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        if (Fires(FaultMoment.AfterCommit))
            throw new TimeoutException("Test: the connection broke after the commit.");

        return Task.CompletedTask;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await ActIfAskedAsync(command);
        return result;
    }

    // SaveChanges reads its row counts, so its UPDATE is a reader; ExecuteUpdate is a non-query.
    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await ActIfAskedAsync(command);
        return result;
    }

    private async Task ActIfAskedAsync(DbCommand command)
    {
        if (_next.Value is { Table: { } table } fault
            && command.CommandText.Contains("UPDATE", StringComparison.Ordinal)
            && command.CommandText.Contains($"[{table}]", StringComparison.Ordinal)
            && Fires(FaultMoment.Update))
        {
            if (fault.Work is null)
                throw new InvalidOperationException($"Test: the update of {table} failed.");

            await fault.Work();
        }
    }

    private bool Fires(FaultMoment moment) => _next.Value is { } fault && fault.Moment == moment && fault.TryFire();

    internal enum FaultMoment
    {
        BeforeCommit = 1,
        AfterCommit = 2,
        Update = 3,
    }

    public sealed class Fault
    {
        internal Fault(FaultMoment moment, string? table) => (Moment, Table) = (moment, table);

        internal FaultMoment Moment { get; }

        internal string? Table { get; }

        internal Func<Task>? Work { get; init; }

        internal int Skip { get; set; }

        /// <summary>A test must check it: a fault that never happened proves nothing.</summary>
        public bool Fired { get; private set; }

        internal bool TryFire()
        {
            if (Fired || Skip-- > 0)
                return false;

            Fired = true;
            return true;
        }
    }
}
