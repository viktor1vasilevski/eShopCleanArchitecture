using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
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
    IValidator<LoginRequest> loginValidator,
    IValidator<RegisterRequest> registerValidator) : Controller
{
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

        var result = await accountService.LoginAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error);
            return View(ClearPassword(model));
        }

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

        TempData.SetStatusMessage("Welcome! Your account is ready. You can now review products.");
        return this.RedirectToLocal(model.ReturnUrl, () => RedirectToAction("Index", "Home"));
    }

    [HttpPost]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await accountService.LogoutAsync(cancellationToken);
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied() => View();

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
