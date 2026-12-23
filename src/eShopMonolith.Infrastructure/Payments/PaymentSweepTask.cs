using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Background;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.Infrastructure.Payments;

/// <summary>
/// Every sweep, so only while somebody uses the shop: an unpaid order can wait longer than its hold time, but then nobody
/// was there to buy its stock.
/// </summary>
internal sealed class PaymentSweepTask(IServiceScopeFactory scopeFactory, IPaymentGateway gateway) : ISweepTask
{
    public string Name => "open payments";

    public async Task RunIfDueAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        if (!gateway.IsEnabled)
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPaymentProcessor>().FinishOpenAsync(cancellationToken);
    }
}
