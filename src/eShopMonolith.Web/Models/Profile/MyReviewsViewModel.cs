using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Models.Profile;

public sealed class MyReviewsViewModel
{
    public required PagedResult<MyReviewResponse> Reviews { get; init; }

    public PagerViewModel Pager => new()
    {
        Page = Reviews.Page,
        TotalPages = Reviews.TotalPages,
        TotalCount = Reviews.TotalCount,
        RouteValues = new Dictionary<string, string?>(),
    };
}
