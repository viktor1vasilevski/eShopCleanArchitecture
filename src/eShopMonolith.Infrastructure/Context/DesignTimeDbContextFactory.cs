using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace eShopMonolith.Infrastructure.Context;

/// <summary>
/// Used only by the EF Core tools (<c>dotnet ef migrations add</c>, <c>database update</c>, <c>migrations bundle</c>),
/// so they do not depend on the web app's configuration (User Secrets, environment).
/// The default targets the local SQL Server; pass <c>--connection</c> to target another database.
/// The string contains no credentials.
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
