using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace eShopMonolith.Infrastructure.Context;

/// <summary>
/// For the EF Core tools only, so they do not depend on the web app's configuration. Local SQL Server by default
/// (no credentials); <c>--connection</c> targets another database.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    private const string LocalConnectionString =
        "Server=.;Database=eShopMonolith;Trusted_Connection=True;TrustServerCertificate=True";

    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(LocalConnectionString, sql => sql.EnableRetryOnFailure())
            .Options);
}
