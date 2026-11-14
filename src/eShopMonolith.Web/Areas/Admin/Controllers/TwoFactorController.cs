using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Web.Areas.Admin.Models.TwoFactor;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Services;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

/// <summary>
/// Two-factor sign-in for the admin: set it up (QR code, first code, recovery codes), renew the recovery codes, or start
/// again with a new phone. The only admin page a password-only session may open.
/// </summary>
[AllowWithoutSecondFactor]
public sealed class TwoFactorController(
    IAccountService accountService,
    IValidator<EnableTwoFactorRequest> enableValidator) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var setup = await accountService.GetTwoFactorSetupAsync(UserId, cancellationToken);
        if (setup.IsFailure)
            return Challenge();

        if (setup.Value.IsEnabled)
        {
            // Turned on – but not in this session (e.g. on another device before this cookie was renewed): this session
            // must prove the second factor too, so it signs in again.
            if (!SignedInWithSecondFactor)
                return await SignInAgainAsync(cancellationToken);

            return View("Manage", new TwoFactorManageViewModel { RecoveryCodesLeft = setup.Value.RecoveryCodesLeft });
        }

        return View("Setup", SetupModel(setup.Value));
    }

    [HttpPost]
    public async Task<IActionResult> Enable(TwoFactorSetupViewModel model, CancellationToken cancellationToken)
    {
        var request = new EnableTwoFactorRequest(model.Code ?? string.Empty);
        ModelState.AddValidationErrors(await enableValidator.ValidateAsync(request, cancellationToken));

        if (ModelState.IsValid)
        {
            var enabled = await accountService.EnableTwoFactorAsync(UserId, request, cancellationToken);
            if (enabled.IsSuccess)
                return View("RecoveryCodes", new TwoFactorRecoveryCodesViewModel { Codes = enabled.Value, IsFirstSetup = true });

            ModelState.AddResultError(enabled.Error, new Dictionary<string, string> { ["Account.InvalidTwoFactorCode"] = nameof(model.Code) });
        }

        // The same key again (it is made only once): the QR code the admin already scanned stays valid.
        var setup = await accountService.GetTwoFactorSetupAsync(UserId, cancellationToken);
        return setup.IsFailure ? Challenge() : View("Setup", SetupModel(setup.Value));
    }

    [HttpPost]
    public async Task<IActionResult> RenewRecoveryCodes(CancellationToken cancellationToken)
    {
        if (!SignedInWithSecondFactor)
            return RedirectToAction(nameof(Index));

        var renewed = await accountService.RenewRecoveryCodesAsync(UserId, cancellationToken);
        if (renewed.IsFailure)
        {
            SetErrorMessage(renewed.Error.Message);
            return RedirectToAction(nameof(Index));
        }

        return View("RecoveryCodes", new TwoFactorRecoveryCodesViewModel { Codes = renewed.Value, IsFirstSetup = false });
    }

    [HttpPost]
    public async Task<IActionResult> Reset(CancellationToken cancellationToken)
    {
        if (!SignedInWithSecondFactor)
            return RedirectToAction(nameof(Index));

        var reset = await accountService.ResetAuthenticatorAsync(UserId, cancellationToken);
        if (reset.IsFailure)
            SetErrorMessage(reset.Error.Message);
        else
            SetStatusMessage("The old authenticator no longer works. Scan the new QR code with your phone.");

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ForgetDevices(CancellationToken cancellationToken)
    {
        if (!SignedInWithSecondFactor)
            return RedirectToAction(nameof(Index));

        var forgotten = await accountService.ForgetRememberedDevicesAsync(UserId, cancellationToken);
        if (forgotten.IsFailure)
            SetErrorMessage(forgotten.Error.Message);
        else
            SetStatusMessage("Done. Every device asks for the code again at the next sign-in, and your other sessions are signed out.");

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SignInAgainAsync(CancellationToken cancellationToken)
    {
        await accountService.LogoutAsync(cancellationToken);
        TempData.SetStatusMessage("Two-factor sign-in is on for your account. Log in again with your password and the code from your phone.");
        return RedirectToAction("Login", "Account", new { area = "" });
    }

    private static TwoFactorSetupViewModel SetupModel(Application.Responses.Account.TwoFactorSetupResponse setup) => new()
    {
        SharedKey = setup.SharedKey,
        QrCodeDataUri = QrCodeImage.ToDataUri(setup.AuthenticatorUri),
    };

    // [Authorize] (AdminControllerBase) guarantees a signed-in admin, so the id claim is always there.
    private string UserId => User.GetUserId()!;
}
