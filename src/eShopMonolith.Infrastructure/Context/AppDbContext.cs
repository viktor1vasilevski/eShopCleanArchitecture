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
/// The <b>only</b> context: Identity and every shop table, one migration history. Also the <see cref="IUnitOfWork"/>,
/// so whatever a use case changed through any repository is saved in one transaction.
/// </summary>
public sealed class AppDbContext : IdentityDbContext<AppUser>, IUnitOfWork
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
        // Also a concurrency conflict, for which EF Core calls no interceptor: a later save must not write these entries.
        SaveChangesFailed += (_, _) => Interceptors.AuditTrailInterceptor.Forget(this);
    }

    // https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;
    private const int ForeignKeyViolation = 547;

    /// <summary>For Infrastructure queries that join with Identity. Application uses repositories.</summary>
    internal DbSet<Customer> Customers => Set<Customer>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // OAuth for the MCP endpoint, in the same database and migration history.
        builder.UseOpenIddict();

        // Readable order numbers: 2026-001000, 2026-001001, ...
        builder.HasSequence<int>(Configurations.OrderConfiguration.NumberSequence).StartsAt(1000);

        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // The domain creates the ids. With EF Core's default ("generated on add") a new entity that already has an id
        // and is found through a navigation is taken for an existing row: an UPDATE of 0 rows, a false concurrency
        // conflict. ValueGeneratedNever makes it Added.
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
    /// Explicit, so EF Core and Identity keep the row count while the application sees a <see cref="Result"/>.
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
    /// With retry-on-failure, our own transaction must run inside the execution strategy. A failed attempt is rolled
    /// back and its tracked changes forgotten, so a later save of this request cannot write them.
    /// </summary>
    async Task<Result> IUnitOfWork.ExecuteInTransactionAsync(
        Func<CancellationToken, Task<Result>> work, IsolationLevel isolationLevel,
        Func<CancellationToken, Task<bool>>? isCommitted, CancellationToken cancellationToken)
    {
        var strategy = Database.CreateExecutionStrategy();
        var attempt = 0;
        // The outcome of an attempt whose commit was sent: if it is retried, the answer never came.
        Result? unconfirmed = null;
        var result = await strategy.ExecuteAsync(async () =>
        {
            // A retry starts from a clean context: what the failed attempt tracked is not what the database holds.
            if (++attempt > 1)
                ChangeTracker.Clear();

            if (unconfirmed is not null && isCommitted is not null && await isCommitted(cancellationToken))
                return unconfirmed;

            unconfirmed = null;
            await using var transaction = await Database.BeginTransactionAsync(isolationLevel, cancellationToken);
            var outcome = await work(cancellationToken);
            if (outcome.IsSuccess)
            {
                unconfirmed = outcome;
                await transaction.CommitAsync(cancellationToken);
            }

            return outcome;
        });

        if (result.IsFailure)
            ChangeTracker.Clear();

        return result;
    }
}
