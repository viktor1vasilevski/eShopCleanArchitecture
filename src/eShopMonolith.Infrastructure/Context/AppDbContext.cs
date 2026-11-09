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
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser>(options), IUnitOfWork
{
    // https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;
    private const int ForeignKeyViolation = 547;

    /// <summary>For Infrastructure-only queries that join with Identity (claims, profile). Application uses repositories.</summary>
    internal DbSet<Customer> Customers => Set<Customer>();

    internal DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Readable order numbers: 2026-001000, 2026-001001, ...
        builder.HasSequence<int>(Configurations.OrderConfiguration.NumberSequence).StartsAt(1000);

        // Entity configurations (IEntityTypeConfiguration<T>) live in Configurations/.
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);    }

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
}
