using eShopMonolith.Infrastructure.Background;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;

namespace eShopMonolith.Infrastructure.Seed;

/// <summary>
/// Deletes OAuth tokens and authorizations that can never be used again – expired, redeemed or revoked – at most once a
/// day (Phase 22). A sweep task of the background work (Phase 18): it runs while the database is awake anyway, and needs
/// no scheduler package. Valid permanent authorizations ("Connected apps") are kept.
/// </summary>
internal sealed class OAuthPruningTask(IServiceScopeFactory scopeFactory) : ISweepTask
{
    /// <summary>Kept for a while after they stopped working: long enough to see what happened, as long as a refresh token lives.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(14);

    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    private DateTime _lastRunUtc = DateTime.MinValue;

    public string Name => "OAuth pruning";

    public async Task RunIfDueAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        if (utcNow - _lastRunUtc < Interval)
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        var threshold = new DateTimeOffset(utcNow - KeepFor, TimeSpan.Zero);
        await scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().PruneAsync(threshold, cancellationToken);
        await scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>().PruneAsync(threshold, cancellationToken);
        _lastRunUtc = utcNow;
    }
}
