using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Says about every message what the test told it to.</summary>
internal sealed class FakePaymentNotificationReader : IPaymentNotificationReader
{
    public bool IsEnabled { get; set; } = true;

    public Result<string?> Answer { get; set; } = Result.Success<string?>(null);

    public Task<Result<string?>> ReadAsync(PaymentNotification notification, CancellationToken cancellationToken = default) =>
        Task.FromResult(Answer);
}
