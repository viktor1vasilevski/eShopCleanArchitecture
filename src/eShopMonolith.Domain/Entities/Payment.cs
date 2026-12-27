using eShopMonolith.Domain.Constants;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// The one online payment of an <see cref="Order"/>, which creates it and moves it along. Nothing about the payer is
/// kept: it outlives the customer's account.
/// <code>
/// Started ──money──► Completed ──order cancelled──► RefundPending ──► Refunded, or RefundFailed
///    │                                                   ▲
///    ├──money for an order cancelled meanwhile────────────┤
///    └──► Expired ──money after all──────────────────────┘
/// Started or Expired ──another amount──► NeedsReview: a person decides
/// </code>
/// A card the bank declines changes no status: the payment stays Started, and the next card gets a purchase of its own.
/// </summary>
public sealed class Payment : Entity
{
    public const int ProviderMaxLength = 20;
    public const int ReferenceMaxLength = 64;
    public const int ApprovalUrlMaxLength = 500;
    public const int CurrencyLength = 3;

    /// <summary>Thieves try stolen cards in small shops: the bank's answer tells them which one works.</summary>
    public const int MaxDeclinedCards = 5;

    /// <summary>E.g. "PayPal": who to ask about this payment.</summary>
    public string Provider { get; private set; } = null!;

    public PaymentChannel Channel { get; private set; }

    public PaymentStatus Status { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>ISO 4217.</summary>
    public string Currency { get; private set; } = null!;

    /// <summary>The provider's id of the purchase; <c>null</c> until the provider answered, and after a declined card.</summary>
    public string? ProviderReference { get; private set; }

    /// <summary>
    /// Where the customer approves the payment; only for <see cref="PaymentChannel.ProviderPage"/>. Whoever has it can pay:
    /// never log it.
    /// </summary>
    public string? ApprovalUrl { get; private set; }

    /// <summary>The provider's id of the money taken, also of the wrong amount; a refund needs it.</summary>
    public string? CaptureReference { get; private set; }

    public int DeclinedCards { get; private set; }

    public bool AcceptsAnotherCard => DeclinedCards < MaxDeclinedCards;

    public DateTime? CompletedAtUtc { get; private set; }
    public DateTime? RefundedAtUtc { get; private set; }

    // For EF Core only.
    private Payment() { }

    internal static Payment Start(string provider, PaymentChannel channel, decimal amount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(provider.Length, ProviderMaxLength);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        return new Payment { Provider = provider, Channel = channel, Amount = amount, Currency = ShopCurrency.Code, Status = PaymentStatus.Started };
    }

    /// <summary>The provider knows the purchase now. Repeating the same answer changes nothing.</summary>
    /// <param name="approvalUrl"><c>null</c> for a card: the customer stays in the shop.</param>
    public void RecordStart(string providerReference, string? approvalUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerReference);
        if (Channel != PaymentChannel.Card)
            ArgumentException.ThrowIfNullOrWhiteSpace(approvalUrl);
        else if (approvalUrl is not null)
            throw new ArgumentException("A card payment has no page to go to.", nameof(approvalUrl));

        // A second purchase would make the shop forget the first, which the customer may be paying right now.
        if (Status != PaymentStatus.Started || (ProviderReference is not null && ProviderReference != providerReference))
            throw InvalidTransition("The payment was already started.");
        if (!AcceptsAnotherCard)
            throw new DomainException(DomainErrorCodes.PaymentTooManyDeclinedCards, "Too many cards were declined for this order.");

        ProviderReference = providerReference;
        ApprovalUrl = approvalUrl;
    }

    /// <summary>
    /// The bank declined the card, and the provider takes no other card for this purchase. Forgetting it is safe only
    /// because it can never be paid any more.
    /// </summary>
    /// <returns><c>false</c> if this is not the purchase the payment waits for, e.g. because it was reported before.</returns>
    public bool RecordDecline(string providerReference)
    {
        if (Channel != PaymentChannel.Card)
            throw new InvalidOperationException("On its own page the provider asks for another card itself.");
        if (Status != PaymentStatus.Started || ProviderReference != providerReference)
            return false;

        ProviderReference = null;
        DeclinedCards++;
        return true;
    }

    public void MarkRefunded(DateTime utcNow)
    {
        EndRefund(PaymentStatus.Refunded);
        RefundedAtUtc = utcNow;
    }

    public void MarkRefundFailed() => EndRefund(PaymentStatus.RefundFailed);

    /// <summary><c>false</c> if this money was recorded before, or is not the amount of the order.</summary>
    internal bool Complete(string captureReference, decimal amount, string currency, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(captureReference);

        if (Status is not (PaymentStatus.Started or PaymentStatus.Expired))
            return false;

        CaptureReference = captureReference;
        if (amount != Amount || currency != Currency)
        {
            Status = PaymentStatus.NeedsReview;
            return false;
        }

        Status = PaymentStatus.Completed;
        CompletedAtUtc = utcNow;
        return true;
    }

    /// <summary>Only if there is money: a started payment stays started, because the customer may be paying right now.</summary>
    internal void RefundIfCompleted()
    {
        if (Status == PaymentStatus.Completed)
            Status = PaymentStatus.RefundPending;
    }

    internal void Expire()
    {
        if (Status != PaymentStatus.Started)
            throw InvalidTransition("Only a payment that was not made can expire.");

        Status = PaymentStatus.Expired;
    }

    private void EndRefund(PaymentStatus end)
    {
        if (Status != PaymentStatus.RefundPending)
            throw InvalidTransition("There is no refund to finish.");

        Status = end;
    }

    private static DomainException InvalidTransition(string message) => new(DomainErrorCodes.PaymentInvalidTransition, message);
}
