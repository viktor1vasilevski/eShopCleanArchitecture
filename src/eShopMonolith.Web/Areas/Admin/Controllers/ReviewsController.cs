using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Web.Areas.Admin.Models.Reviews;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

/// <summary>Moderation: nothing a customer writes is public until it is approved here.</summary>
public sealed class ReviewsController(
    IReviewModerationService moderationService,
    IValidator<RejectReviewRequest> rejectValidator) : AdminControllerBase
{
    public const string FilterPending = "pending";
    public const string FilterApproved = "approved";
    public const string FilterRejected = "rejected";
    public const string FilterAll = "all";

    [HttpGet]
    public async Task<IActionResult> Index(string? status, string? search, int page = 1, CancellationToken cancellationToken = default)
    {
        // Pending first: that is the work waiting for the admin.
        var filter = status is FilterApproved or FilterRejected or FilterAll ? status : FilterPending;
        var request = new ReviewModerationListRequest
        {
            Status = filter switch
            {
                FilterApproved => ReviewStatus.Approved,
                FilterRejected => ReviewStatus.Rejected,
                FilterAll => null,
                _ => ReviewStatus.Pending,
            },
            Search = search,
            Page = page,
        };

        var reviews = await moderationService.GetPagedAsync(request, cancellationToken);
        var pendingCount = await moderationService.CountPendingAsync(cancellationToken);

        return View(new ReviewIndexViewModel
        {
            Reviews = reviews,
            Status = filter,
            Search = request.Search,
            PendingCount = pendingCount,
        });
    }

    [HttpPost]
    public async Task<IActionResult> Approve(Guid id, string? concurrencyToken, string? returnUrl, CancellationToken cancellationToken)
    {
        var result = await moderationService.ApproveAsync(id, concurrencyToken ?? string.Empty, cancellationToken);
        return Done(result, "The review is now published.", returnUrl);
    }

    [HttpPost]
    public async Task<IActionResult> Reject(Guid id, string? reason, string? concurrencyToken, string? returnUrl, CancellationToken cancellationToken)
    {
        var request = new RejectReviewRequest(reason, concurrencyToken ?? string.Empty);
        var validation = await rejectValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            SetErrorMessage(validation.Errors[0].ErrorMessage);
            return RedirectToLocalOrIndex(returnUrl);
        }

        var result = await moderationService.RejectAsync(id, request, cancellationToken);
        return Done(result, "The review was rejected. Its author can see the reason and edit it.", returnUrl);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id, string? returnUrl, CancellationToken cancellationToken)
    {
        var result = await moderationService.DeleteAsync(id, cancellationToken);
        return Done(result, "The review was deleted.", returnUrl);
    }

    private IActionResult Done(Result result, string successMessage, string? returnUrl)
    {
        if (result.IsSuccess)
            SetStatusMessage(successMessage);
        else if (result.Error == CommonErrors.ConcurrencyConflict)
            SetErrorMessage("The author changed this review in the meantime. Read the new version before deciding.");
        else
            SetErrorMessage(result.Error.Message);

        return RedirectToLocalOrIndex(returnUrl);
    }
}
