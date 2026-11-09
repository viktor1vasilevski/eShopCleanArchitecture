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
    IValidator<LoginRequest> loginValidator) : Controller
{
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
}
