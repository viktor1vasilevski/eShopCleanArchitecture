using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Models.Account;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

public sealed class AccountController(
    IAccountService accountService,
    IValidator<ChangePasswordRequest> changePasswordValidator) : AdminControllerBase
{
    [HttpGet]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model, CancellationToken cancellationToken)
    {
        var request = new ChangePasswordRequest(
            model.CurrentPassword ?? string.Empty,
            model.NewPassword ?? string.Empty,
            model.ConfirmNewPassword ?? string.Empty);

        ModelState.AddValidationErrors(await changePasswordValidator.ValidateAsync(request, cancellationToken));
        // Passwords are never sent back to the browser.
        if (!ModelState.IsValid)
            return View(new ChangePasswordViewModel());

        // Identity puts the user id into the NameIdentifier claim of the auth cookie.
        if (User.GetUserId() is not { } userId)
            return Challenge();

        var result = await accountService.ChangePasswordAsync(userId, request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error);
            return View(new ChangePasswordViewModel());
        }

        // Post/Redirect/Get: a browser refresh must not resubmit the form.
        SetStatusMessage("Your password has been changed.");
        return RedirectToAction(nameof(ChangePassword));
    }
}
