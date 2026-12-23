namespace eShopMonolith.Domain.Enums;

/// <summary>Where the money of an online order is. No member uses 0. The transitions: <c>Payment</c>.</summary>
public enum PaymentStatus
{
    /// <summary>Not paid as far as the shop knows. Only the provider knows for sure.</summary>
    Started = 1,

    /// <summary>The shop has the money.</summary>
    Completed = 2,

    /// <summary>The shop has money it must give back, and has not yet.</summary>
    RefundPending = 3,

    /// <summary>Final.</summary>
    Refunded = 4,

    /// <summary>The provider refuses the refund: a person must look at it.</summary>
    RefundFailed = 5,

    /// <summary>Never paid.</summary>
    Expired = 6,

    /// <summary>The provider took another amount than the order's. Final for the program: a person must look at it.</summary>
    NeedsReview = 7,
}
