namespace eShopMonolith.Application.Responses.Order;

/// <summary>A row in the admin's customer list: the account (Identity) and the shop's counts, from one query.</summary>
public sealed record CustomerSummaryResponse(
    string UserId,
    string Email,
    string DisplayName,
    DateTime RegisteredAtUtc,
    bool IsBlocked,
    int OrderCount,
    int ReviewCount,
    Guid CustomerId);
