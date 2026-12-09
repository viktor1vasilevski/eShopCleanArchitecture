using eShopMonolith.Infrastructure.Background;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;

namespace eShopMonolith.Infrastructure.Seed;

/// <summary>
/// Deletes OAuth tokens and authorizations that can never be used again, at most once a day. Valid connections stay.
/// </summary>
internal sealed class OAuthPruningTask(IServiceScopeFactory scopeFactory) : ISweepTask
{
    /// <summary>Long enough to see what happened: as long as a refresh token lives.</summary>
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
