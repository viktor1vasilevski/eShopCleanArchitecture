using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Requests.Review;

/// <summary>Reviews for the admin. <see cref="PagedRequest.Search"/> matches the author, title or text.</summary>
public sealed record ReviewModerationListRequest : PagedRequest
{
    /// <summary><c>null</c> = all statuses.</summary>
    public ReviewStatus? Status { get; init; }
}
