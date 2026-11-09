namespace eShopMonolith.Domain.Enums;

/// <summary>Moderation state of a review. No member uses 0, so an unset value is never mistaken for a real one.</summary>
public enum ReviewStatus
{
    /// <summary>Written or edited by the customer, waiting for the admin. Not public.</summary>
    Pending = 1,

    /// <summary>Public and counted in the product's rating.</summary>
    Approved = 2,

    /// <summary>Not public. The author sees the reason and may edit the review (it then becomes Pending again).</summary>
    Rejected = 3,
}
