using System.Data.Common;
using eShopMonolith.Infrastructure.Background;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace eShopMonolith.Infrastructure.Interceptors;

/// <summary>
/// Tells <see cref="DatabaseActivity"/> about every connection EF Core opens – queries, saves, Identity, the health
/// check. Only successful opens count: a failed one did not reach the database.
/// </summary>
internal sealed class DatabaseActivityInterceptor(DatabaseActivity activity) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) =>
        activity.ConnectionOpened();

    public override Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        activity.ConnectionOpened();
        return Task.CompletedTask;
    }
}
