namespace eShopMonolith.Application.Interfaces;

public interface IPaymentProcessor
{
    /// <summary>
    /// Finishes what nobody came back for: takes approved payments, cancels orders not paid in time, and repeats refunds.
    /// </summary>
    Task FinishOpenAsync(CancellationToken cancellationToken = default);
}
