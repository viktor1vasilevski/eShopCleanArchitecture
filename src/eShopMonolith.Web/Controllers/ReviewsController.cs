using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Models.Reviews;
using eShopMonolith.Web.Options;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace eShopMonolith.Web.Controllers;

/// <summary>A customer writes, edits and deletes their own reviews. Admins moderate them in the Admin area.</summary>
[Authorize(Roles = Roles.Customer)]
public sealed class ReviewsController(
    IReviewService reviewService,
    ICatalogService catalogService,
    IValidator<ReviewRequest> validator) : Controller
{
    private const string PendingMessage = "Thank you! Your review will appear in the shop once it is approved.";

    // Which form field shows an error, by error-code prefix (domain codes).
    private static readonly Dictionary<string, string> FieldsByErrorCode = new()
    {
        ["Rating."] = nameof(ReviewFormViewModel.Rating),
        ["Review.Title"] = nameof(ReviewFormViewModel.Title),
        ["Review.Text"] = nameof(ReviewFormViewModel.Text),
    };

    [HttpGet]
    public async Task<IActionResult> Create(Guid productId, CancellationToken cancellationToken)
    {
        // Only one review per product: send the customer to the one they already wrote.
        var existing = await reviewService.GetMyReviewAsync(UserId, productId, cancellationToken);
        if (existing is not null)
            return RedirectToAction(nameof(Edit), new { id = existing.Id });

        var product = await catalogService.GetProductAsync(productId, cancellationToken);
        if (product.IsFailure)
            return NotFound();

        return View(new ReviewFormViewModel { ProductId = productId, ProductName = product.Value.Name });
    }

    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Reviews)]
    public async Task<IActionResult> Create(Guid productId, ReviewFormViewModel model, CancellationToken cancellationToken)
    {
        var product = await catalogService.GetProductAsync(productId, cancellationToken);
        if (product.IsFailure)
            return NotFound();

        model.ProductId = productId;
        model.ProductName = product.Value.Name;

        var request = ToRequest(model);
        ModelState.AddValidationErrors(await validator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return View(model);

        var result = await reviewService.CreateAsync(UserId, productId, request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error, FieldsByErrorCode);
            return View(model);
        }

        TempData.SetStatusMessage(PendingMessage);
        return RedirectToAction("Details", "Products", new { id = productId });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var result = await reviewService.GetMyReviewByIdAsync(UserId, id, cancellationToken);
        if (result.IsFailure)
            return NotFound();

        var review = result.Value;
        return View(new ReviewFormViewModel
        {
            Rating = review.Rating,
            Title = review.Title,
            Text = review.Text,
            ProductId = review.ProductId,
            ProductName = review.ProductName,
            WasApproved = review.Status == ReviewStatus.Approved,
        });
    }

    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Reviews)]
    public async Task<IActionResult> Edit(Guid id, ReviewFormViewModel model, CancellationToken cancellationToken)
    {
        var current = await reviewService.GetMyReviewByIdAsync(UserId, id, cancellationToken);
        if (current.IsFailure)
            return NotFound();

        model.ProductId = current.Value.ProductId;
        model.ProductName = current.Value.ProductName;
        model.WasApproved = current.Value.Status == ReviewStatus.Approved;

        var request = ToRequest(model);
        ModelState.AddValidationErrors(await validator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return View(model);

        var result = await reviewService.UpdateAsync(UserId, id, request, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error == ReviewErrors.NotFound)
                return NotFound();

            ModelState.AddResultError(result.Error, FieldsByErrorCode);
            return View(model);
        }

        TempData.SetStatusMessage(PendingMessage);
        return RedirectToAction("Details", "Products", new { id = model.ProductId });
    }

    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Reviews)]
    public async Task<IActionResult> Delete(Guid id, string? returnUrl, CancellationToken cancellationToken)
    {
        var result = await reviewService.DeleteAsync(UserId, id, cancellationToken);
        if (result.Error == ReviewErrors.NotFound)
            return NotFound();

        if (result.IsFailure)
            TempData.SetErrorMessage(result.Error.Message);
        else
            TempData.SetStatusMessage("Your review was deleted.");

        return this.RedirectToLocal(returnUrl, () => RedirectToAction("Reviews", "Profile"));
    }

    private static ReviewRequest ToRequest(ReviewFormViewModel model) =>
        new(model.Rating ?? 0, model.Title, model.Text ?? string.Empty);

    // [Authorize] guarantees a signed-in user, so the id claim is always there.
    private string UserId => User.GetUserId()!;
}
