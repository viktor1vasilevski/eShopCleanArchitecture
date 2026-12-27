using System.Collections.Concurrent;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.TestSupport;

/// <summary>
/// A bank in memory that behaves like a real provider: it remembers purchases, takes and returns money once however
/// often it is asked, and can do what it was asked and then not answer.
/// </summary>
public sealed class FakePaymentGateway : IPaymentGateway
{
    public const string ProviderName = "Bank";

    private readonly ConcurrentDictionary<(Guid PaymentId, int Attempt), FakePurchase> _purchases = new();

    public bool IsEnabled { get; set; } = true;

    public string Provider => ProviderName;

    /// <summary>Where customers approve. The browser tests put a real page there.</summary>
    public Uri? PageOrigin { get; set; } = new("https://bank.test");

    public CardFields? CardFields => IsEnabled ? new(new Uri(PageOrigin!, "/sdk.js"), "public-client-id") : null;

    /// <summary>While set, no purchase can be started.</summary>
    public Error? StartError { get; set; }

    /// <summary>Runs after the bank created the purchase, before the shop hears of it.</summary>
    public Func<Task>? BeforeStartAnswer { get; set; }

    public int PurchaseCount => _purchases.Count;

    /// <param name="attempt">For a card: 2 is the purchase after the first declined one.</param>
    public FakePurchase PurchaseOf(Guid paymentId, int attempt = 1) => _purchases[(paymentId, attempt)];

    public FakePurchase? FindPurchase(string reference) => Find(p => p.Reference == reference);

    public async Task<Result<StartedPayment>> StartAsync(PaymentStart start, CancellationToken cancellationToken = default)
    {
        var reference = await StartCardAsync(start, attempt: 1, cancellationToken);
        return reference.IsSuccess
            ? Result.Success(new StartedPayment(reference.Value, new Uri(PageOrigin!, $"/pay/{reference.Value}").AbsoluteUri))
            : Result.Failure<StartedPayment>(reference.Error);
    }

    public async Task<Result<string>> StartCardAsync(PaymentStart start, int attempt, CancellationToken cancellationToken = default)
    {
        if (StartError is { } error)
            return Result.Failure<string>(error);

        var purchase = _purchases.GetOrAdd((start.PaymentId, attempt), _ => new FakePurchase(start));
        if (BeforeStartAnswer is { } hook)
            await hook();

        return Result.Success(purchase.Reference);
    }

    public Task<Result<ProviderPayment>> GetAsync(string providerReference, CancellationToken cancellationToken = default)
    {
        var purchase = Find(p => p.Reference == providerReference);
        return Task.FromResult(purchase is null || purchase.Error is not null
            ? Result.Failure<ProviderPayment>(purchase?.Error ?? PaymentErrors.ProviderRejected)
            : Result.Success(purchase.State()));
    }

    public async Task<Result<ProviderPayment>> CaptureAsync(string providerReference, CancellationToken cancellationToken = default)
    {
        if (Find(p => p.Reference == providerReference) is not { } purchase)
            return Result.Failure<ProviderPayment>(PaymentErrors.ProviderRejected);

        purchase.Capture();
        if (purchase.BeforeCaptureAnswer is { } hook)
            await hook();

        return purchase.LosesCaptureAnswer
            ? Result.Failure<ProviderPayment>(PaymentErrors.ProviderUnavailable)
            : Result.Success(purchase.State());
    }

    public Task<Result<RefundOutcome>> RefundAsync(PaymentRefund refund, CancellationToken cancellationToken = default)
    {
        var purchase = Find(p => p.CaptureReference == refund.CaptureReference);
        if (purchase is null || purchase.Error is not null)
            return Task.FromResult(Result.Failure<RefundOutcome>(purchase?.Error ?? PaymentErrors.ProviderRejected));

        if (purchase.RefundAnswer == RefundOutcome.Refunded)
            purchase.Refunded = refund.Amount;
        return Task.FromResult(Result.Success(purchase.RefundAnswer));
    }

    private FakePurchase? Find(Func<FakePurchase, bool> predicate) => _purchases.Values.FirstOrDefault(predicate);
}

/// <summary>What the bank knows about one purchase, and how it behaves for it.</summary>
public sealed class FakePurchase(PaymentStart start)
{
    private int _captures;

    public string Reference { get; } = $"P-{Guid.NewGuid():N}";
    public string? CaptureReference { get; private set; }
    /// <summary>Where the bank sends the customer back to.</summary>
    public PaymentReturnLinks Links => start.Links;
    public ProviderPaymentStatus Status { get; private set; } = ProviderPaymentStatus.NotPaid;

    /// <summary>What the bank says it took; a test changes it to make the bank wrong.</summary>
    public decimal Amount { get; set; } = start.Amount;

    /// <summary>What the customer got back.</summary>
    public decimal Refunded { get; set; }

    /// <summary>How often money was taken. More than once would be a disaster.</summary>
    public int Captures => _captures;

    /// <summary>While set, the bank answers this to every question about the purchase.</summary>
    public Error? Error { get; set; }

    /// <summary>The money is taken, but the answer never comes.</summary>
    public bool LosesCaptureAnswer { get; set; }

    /// <summary>What a capture leads to: <c>Completed</c>, <c>Pending</c> while the bank checks it, or <c>Declined</c>.</summary>
    public ProviderPaymentStatus CaptureResult { get; set; } = ProviderPaymentStatus.Completed;

    public RefundOutcome RefundAnswer { get; set; } = RefundOutcome.Refunded;

    /// <summary>Runs after the money was taken, before the shop hears of it.</summary>
    public Func<Task>? BeforeCaptureAnswer { get; set; }

    /// <summary>What the customer does on the bank's page, or by typing a card and confirming it.</summary>
    public void Approve() => Status = ProviderPaymentStatus.Approved;

    /// <summary>The bank finished checking a pending payment.</summary>
    public void Complete() => Status = ProviderPaymentStatus.Completed;

    internal void Capture()
    {
        if (Status != ProviderPaymentStatus.Approved)
            return;

        Status = CaptureResult;
        if (Status == ProviderPaymentStatus.Declined)
            return;

        CaptureReference = $"C-{Guid.NewGuid():N}";
        Interlocked.Increment(ref _captures);
    }

    internal ProviderPayment State() => new(Status, CaptureReference, Amount, start.Currency);
}
