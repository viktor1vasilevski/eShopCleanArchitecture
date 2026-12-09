using System.Data;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Converters;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Context;

/// <summary>
/// The <b>only</b> database context: Identity tables and (from Phase 2 on) every shop table, all in the
/// <c>dbo</c> schema, with one migration history. It is also the <see cref="IUnitOfWork"/>, so whatever a
/// use case changed through any repository is saved together in one transaction.
/// </summary>
public sealed class AppDbContext : IdentityDbContext<AppUser>, IUnitOfWork
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
        // Every failed save – also a concurrency conflict, for which EF Core calls no interceptor – drops the audit
        // entries it was about to write, so a later save of this context cannot write them.
        SaveChangesFailed += (_, _) => Interceptors.AuditTrailInterceptor.Forget(this);
    }

    // https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;
    private const int ForeignKeyViolation = 547;

    /// <summary>For Infrastructure-only queries that join with Identity (claims, profile). Application uses repositories.</summary>
    internal DbSet<Customer> Customers => Set<Customer>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // OAuth for the MCP endpoint (Phase 22): OpenIddict's applications, authorizations, scopes and tokens, in the
        // same database and migration history as everything else.
        builder.UseOpenIddict();

        // Readable order numbers: 2026-001000, 2026-001001, ...
        builder.HasSequence<int>(Configurations.OrderConfiguration.NumberSequence).StartsAt(1000);

        // Entity configurations (IEntityTypeConfiguration<T>) live in Configurations/.
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // The domain creates the id (Entity.Id = SequentialGuid.New()), so the database never generates one.
        // EF Core's default for a Guid key is "generated on add", and with that default a NEW entity that already has
        // an id and is found through a navigation (basket.AddItem -> basket.Items) is taken for an EXISTING row:
        // EF sends an UPDATE, it hits 0 rows, and the save fails as a concurrency conflict. That was the bug "a second
        // product cannot be added to the basket". With ValueGeneratedNever EF treats an entity it discovers through a
        // navigation as new (Added) – which, with ids made by the domain, is always right.
        foreach (var entityType in builder.Model.GetEntityTypes()
                     .Where(t => !t.IsOwned() && typeof(Domain.Primitives.Entity).IsAssignableFrom(t.ClrType)))
        {
            builder.Entity(entityType.ClrType).Property(nameof(Domain.Primitives.Entity.Id)).ValueGeneratedNever();
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Every DateTime (and DateTime?) is stored and read back as UTC.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <summary>
    /// Explicit implementation: <see cref="DbContext.SaveChangesAsync(CancellationToken)"/> keeps returning the row
    /// count for EF Core and Identity, while the application sees a <see cref="Result"/> without EF Core types.
    /// </summary>
    async Task<Result> IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return Result.Failure(CommonErrors.Duplicate);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: ForeignKeyViolation })
        {
            return Result.Failure(CommonErrors.InUse);
        }
    }

    /// <summary>
    /// One transaction around a use case that saves more than once – Identity's <c>UserManager</c> saves this context on
    /// every call (Phase 21). With retry-on-failure enabled, a transaction of our own must run inside the execution
    /// strategy: after a transient error the strategy runs <paramref name="work"/> again from the start. Committed only
    /// on success; otherwise the transaction is rolled back (disposed without commit) and whatever the failed attempt
    /// left in the change tracker is forgotten, so a later save of this request cannot write it.
    /// </summary>
    async Task<Result> IUnitOfWork.ExecuteInTransactionAsync(
        Func<CancellationToken, Task<Result>> work, IsolationLevel isolationLevel, CancellationToken cancellationToken)
    {
        var strategy = Database.CreateExecutionStrategy();
        var attempt = 0;
        var result = await strategy.ExecuteAsync(async () =>
        {
            // A retry starts from a clean context: what the failed attempt changed in memory (e.g. a basket it already
            // emptied) was rolled back in the database and must not be seen – or saved – by the next attempt.
            if (++attempt > 1)
                ChangeTracker.Clear();

            await using var transaction = await Database.BeginTransactionAsync(isolationLevel, cancellationToken);
            var outcome = await work(cancellationToken);
            if (outcome.IsSuccess)
                await transaction.CommitAsync(cancellationToken);

            return outcome;
        });

        if (result.IsFailure)
            ChangeTracker.Clear();

        return result;
    }
}
