using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Models.Account;
using eShopMonolith.Web.Options;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace eShopMonolith.Web.Controllers;

public sealed class AccountController(
    IAccountService accountService,
    ICredentialService credentials,
    IValidator<LoginRequest> loginValidator,
    IValidator<RegisterRequest> registerValidator,
    IValidator<ForgotPasswordRequest> forgotPasswordValidator,
    IValidator<ConfirmEmailRequest> confirmEmailValidator,
    IValidator<ResetPasswordRequest> resetPasswordValidator,
    IValidator<TwoFactorSignInRequest> twoFactorValidator) : Controller
{
    /// <summary>The same answer for every address, so the page does not tell who has an account.</summary>
    public const string ResetRequestedMessage =
        "If an account exists for this address, we sent it an e-mail with a link to reset the password. The link works for 1 hour.";

    public const string ConfirmationSentMessage =
        "We sent you a new link to confirm your e-mail address. Check your inbox (and the spam folder).";

    // The user id and the token are hidden fields: their errors are shown at the top of the form.
    private static readonly HashSet<string> LinkFields = [nameof(ResetPasswordViewModel.UserId), nameof(ResetPasswordViewModel.Token)];

    // Which form field shows an error, by error-code prefix.
    private static readonly Dictionary<string, string> RegisterFieldsByErrorCode = new()
    {
        ["DisplayName."] = nameof(RegisterViewModel.DisplayName),
        ["Account.EmailTaken"] = nameof(RegisterViewModel.Email),
        ["Account.RegistrationRejected"] = nameof(RegisterViewModel.Password),
    };

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null) =>
        View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
    {
        var request = new LoginRequest(model.Email?.Trim() ?? string.Empty, model.Password ?? string.Empty, model.RememberMe);

        // Server-side validation is authoritative; browser validation can be bypassed.
        ModelState.AddValidationErrors(await loginValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return View(ClearPassword(model));

        var result = await credentials.LoginAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error);
            return View(ClearPassword(model));
        }

        // The password was right; the account wants the code from the phone next (the admin, Phase 16).
        if (result.Value.RequiresTwoFactor)
            return RedirectToAction(nameof(LoginWithCode), new { returnUrl = model.ReturnUrl, rememberMe = model.RememberMe });

        return this.RedirectToLocal(model.ReturnUrl, () => result.Value.IsAdmin
            ? RedirectToAction("Index", "Dashboard", new { area = "Admin" })
            : RedirectToAction("Index", "Home"));
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Register(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");

        return View(new RegisterViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken cancellationToken)
    {
        var request = new RegisterRequest(
            model.DisplayName ?? string.Empty,
            model.Email?.Trim() ?? string.Empty,
            model.Password ?? string.Empty,
            model.ConfirmPassword ?? string.Empty);

        ModelState.AddValidationErrors(await registerValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return View(ClearPasswords(model));

        var result = await accountService.RegisterAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error, RegisterFieldsByErrorCode);
            return View(ClearPasswords(model));
        }

        TempData.SetStatusMessage(
            "Welcome! Your account is ready. We sent you an e-mail: please confirm your address before your first order.");
        return this.RedirectToLocal(model.ReturnUrl, () => RedirectToAction("Index", "Home"));
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult LoginWithCode(string? returnUrl = null, bool rememberMe = false) =>
        View(new LoginWithCodeViewModel { ReturnUrl = returnUrl, RememberMe = rememberMe });

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public Task<IActionResult> LoginWithCode(LoginWithCodeViewModel model, CancellationToken cancellationToken) =>
        SecondStepAsync(model, isRecoveryCode: false, cancellationToken);

    [HttpGet]
    [AllowAnonymous]
    public IActionResult LoginWithRecoveryCode(string? returnUrl = null) =>
        View(nameof(LoginWithCode), new LoginWithCodeViewModel { ReturnUrl = returnUrl, IsRecoveryCode = true });

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public Task<IActionResult> LoginWithRecoveryCode(LoginWithCodeViewModel model, CancellationToken cancellationToken) =>
        SecondStepAsync(model, isRecoveryCode: true, cancellationToken);

    /// <summary>The code (from the app, or a recovery code) for the user whose password was just checked.</summary>
    private async Task<IActionResult> SecondStepAsync(LoginWithCodeViewModel model, bool isRecoveryCode, CancellationToken cancellationToken)
    {
        model.IsRecoveryCode = isRecoveryCode;
        // A recovery code is the emergency way in: it never makes the browser a remembered one.
        var request = new TwoFactorSignInRequest(
            model.Code ?? string.Empty, model.RememberMe, isRecoveryCode, RememberDevice: !isRecoveryCode && model.RememberDevice);

        ModelState.AddValidationErrors(await twoFactorValidator.ValidateAsync(request, cancellationToken));
        if (ModelState.IsValid)
        {
            var result = await credentials.SignInWithTwoFactorAsync(request, cancellationToken);
            if (result.IsSuccess)
                return this.RedirectToLocal(model.ReturnUrl, () => RedirectToAction("Index", "Dashboard", new { area = "Admin" }));

            // The password step is too long ago: back to the start, with the reason.
            if (result.Error == AccountErrors.TwoFactorSignInExpired)
            {
                TempData.SetErrorMessage(result.Error.Message);
                return RedirectToAction(nameof(Login), new { returnUrl = model.ReturnUrl });
            }

            ModelState.AddResultError(result.Error);
        }

        model.Code = string.Empty;
        return View(nameof(LoginWithCode), model);
    }

    [HttpPost]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await credentials.LogoutAsync(cancellationToken);
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied() => View();

    [HttpGet]
    [AllowAnonymous]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model, CancellationToken cancellationToken)
    {
        var request = new ForgotPasswordRequest(model.Email?.Trim() ?? string.Empty);

        ModelState.AddValidationErrors(await forgotPasswordValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return View(model);

        await accountService.RequestPasswordResetAsync(request, cancellationToken);

        TempData.SetStatusMessage(ResetRequestedMessage);
        return RedirectToAction(nameof(Login));
    }

    /// <summary>
    /// The link from the e-mail opens a page with a button; only the button (a POST) confirms. A GET must not change
    /// anything: mail scanners and link previews open links on their own.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult ConfirmEmail(string? userId, string? token) =>
        View(new ConfirmEmailViewModel { UserId = userId, Token = token });

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailViewModel model, CancellationToken cancellationToken)
    {
        var request = new ConfirmEmailRequest(model.UserId ?? string.Empty, model.Token ?? string.Empty);

        AddLinkValidationErrors(await confirmEmailValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return View(model);

        var result = await accountService.ConfirmEmailAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error);
            return View(model);
        }

        TempData.SetStatusMessage("Thank you! Your e-mail address is confirmed. You can place orders now.");
        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [Authorize(Roles = Roles.Customer)]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ResendConfirmation(string? returnUrl, CancellationToken cancellationToken)
    {
        // The id claim is there: [Authorize] guarantees a signed-in customer.
        await accountService.ResendConfirmationAsync(User.GetUserId()!, cancellationToken);

        TempData.SetStatusMessage(ConfirmationSentMessage);
        return this.RedirectToLocal(returnUrl, () => RedirectToAction("Index", "Checkout"));
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult ResetPassword(string? userId, string? token) =>
        View(new ResetPasswordViewModel { UserId = userId, Token = token });

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model, CancellationToken cancellationToken)
    {
        var request = new ResetPasswordRequest(
            model.UserId ?? string.Empty, model.Token ?? string.Empty,
            model.NewPassword ?? string.Empty, model.ConfirmNewPassword ?? string.Empty);

        AddLinkValidationErrors(await resetPasswordValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return View(ClearPasswords(model));

        var result = await accountService.ResetPasswordAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error, ResetFieldsByErrorCode);
            return View(ClearPasswords(model));
        }

        TempData.SetStatusMessage("Your password was changed. Log in with the new one.");
        return RedirectToAction(nameof(Login));
    }

    private static readonly Dictionary<string, string> ResetFieldsByErrorCode = new()
    {
        ["Account.PasswordRejected"] = nameof(ResetPasswordViewModel.NewPassword),
    };

    /// <summary>Like <see cref="ModelStateExtensions.AddValidationErrors"/>, but errors of hidden link fields go to the top.</summary>
    private void AddLinkValidationErrors(FluentValidation.Results.ValidationResult validation)
    {
        foreach (var error in validation.Errors.Where(e => LinkFields.Contains(e.PropertyName)).DistinctBy(e => e.ErrorMessage))
            ModelState.AddModelError(string.Empty, error.ErrorMessage);

        validation.Errors.RemoveAll(e => LinkFields.Contains(e.PropertyName));
        ModelState.AddValidationErrors(validation);
    }

    private static ResetPasswordViewModel ClearPasswords(ResetPasswordViewModel model)
    {
        model.NewPassword = string.Empty;
        model.ConfirmNewPassword = string.Empty;
        return model;
    }

    private static LoginViewModel ClearPassword(LoginViewModel model)
    {
        model.Password = string.Empty;
        return model;
    }

    private static RegisterViewModel ClearPasswords(RegisterViewModel model)
    {
        model.Password = string.Empty;
        model.ConfirmPassword = string.Empty;
        return model;
    }
}
