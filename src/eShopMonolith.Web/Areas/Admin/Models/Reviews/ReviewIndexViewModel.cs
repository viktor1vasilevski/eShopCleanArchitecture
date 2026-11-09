using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Areas.Admin.Models.Reviews;

public sealed class ReviewIndexViewModel
{
    public required PagedResult<ReviewModerationItemResponse> Reviews { get; init; }

    /// <summary>One of the filter values in <c>ReviewsController</c> (pending, approved, rejected, all).</summary>
    public required string Status { get; init; }

    public string? Search { get; init; }
    public int PendingCount { get; init; }

    public PagerViewModel Pager => new()
    {
        Page = Reviews.Page,
        TotalPages = Reviews.TotalPages,
        TotalCount = Reviews.TotalCount,
        RouteValues = new Dictionary<string, string?> { ["status"] = Status, ["search"] = Search },
    };
}
