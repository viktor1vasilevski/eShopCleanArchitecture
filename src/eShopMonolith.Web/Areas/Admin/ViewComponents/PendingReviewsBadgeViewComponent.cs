using eShopMonolith.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.ViewComponents;

/// <summary>The number of reviews waiting for approval, next to "Reviews" in the admin sidebar.</summary>
public sealed class PendingReviewsBadgeViewComponent(IReviewModerationService moderationService) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync() =>
        View(await moderationService.CountPendingAsync(HttpContext.RequestAborted));
}
