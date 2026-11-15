using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Models.Account;
using eShopMonolith.Web.Models.Profile;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Controllers;

/// <summary>The signed-in customer's own account: name, password, reviews, and deleting the account.</summary>
[Authorize(Roles = Roles.Customer)]
public sealed class ProfileController(
    IAccountService accountService,
    ICredentialService credentials,
    ICustomerService customerService,
    IReviewService reviewService,
    IValidator<ChangeDisplayNameRequest> displayNameValidator,
    IValidator<ChangePasswordRequest> changePasswordValidator,
    IValidator<DeleteAccountRequest> deleteValidator) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var profile = await accountService.GetProfileAsync(UserId, cancellationToken);
        if (profile.IsFailure)
            return Challenge();

        return View(new DisplayNameViewModel { DisplayName = profile.Value.DisplayName, Email = profile.Value.Email });
    }

    [HttpPost]
    public async Task<IActionResult> Index(DisplayNameViewModel model, CancellationToken cancellationToken)
    {
        var request = new ChangeDisplayNameRequest(model.DisplayName ?? string.Empty);

        ModelState.AddValidationErrors(await displayNameValidator.ValidateAsync(request, cancellationToken));
        if (ModelState.IsValid)
        {
            var result = await customerService.ChangeDisplayNameAsync(UserId, request, cancellationToken);
            if (result.IsSuccess)
            {
                // The name is a claim in the cookie; re-issue it so the header shows the new name.
                await credentials.RefreshSignInAsync(UserId, cancellationToken);
                TempData.SetStatusMessage("Your display name was saved.");
                return RedirectToAction(nameof(Index));
            }

            ModelState.AddResultError(result.Error, new Dictionary<string, string> { ["DisplayName."] = nameof(model.DisplayName) });
        }

        var profile = await accountService.GetProfileAsync(UserId, cancellationToken);
        model.Email = profile.IsSuccess ? profile.Value.Email : null;
        return View(model);
    }

    [HttpGet]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model, CancellationToken cancellationToken)
    {
        var request = new ChangePasswordRequest(
            model.CurrentPassword ?? string.Empty, model.NewPassword ?? string.Empty, model.ConfirmNewPassword ?? string.Empty);

        ModelState.AddValidationErrors(await changePasswordValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return View(new ChangePasswordViewModel());

        var result = await credentials.ChangePasswordAsync(UserId, request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error);
            return View(new ChangePasswordViewModel());
        }

        TempData.SetStatusMessage("Your password was changed.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Reviews(int page = 1, CancellationToken cancellationToken = default)
    {
        var reviews = await reviewService.GetMyReviewsAsync(UserId, new MyReviewListRequest { Page = page }, cancellationToken);
        return View(new MyReviewsViewModel { Reviews = reviews });
    }

    [HttpGet]
    public IActionResult Delete() => View(new DeleteAccountViewModel());

    [HttpPost]
    public async Task<IActionResult> Delete(DeleteAccountViewModel model, CancellationToken cancellationToken)
    {
        var request = new DeleteAccountRequest(model.Password ?? string.Empty);

        ModelState.AddValidationErrors(await deleteValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return View(new DeleteAccountViewModel());

        var result = await accountService.DeleteCustomerAsync(UserId, request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddModelError(nameof(model.Password), result.Error.Message);
            return View(new DeleteAccountViewModel());
        }

        TempData.SetStatusMessage("Your account and your reviews were deleted. Goodbye!");
        return RedirectToAction("Index", "Home");
    }

    // [Authorize] guarantees a signed-in user, so the id claim is always there.
    private string UserId => User.GetUserId()!;
}
