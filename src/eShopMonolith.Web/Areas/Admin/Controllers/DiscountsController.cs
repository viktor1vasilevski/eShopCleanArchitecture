using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Responses.Discount;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Web.Areas.Admin.Models;
using eShopMonolith.Web.Areas.Admin.Models.Discounts;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Services;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

public sealed class DiscountsController(
    IDiscountAdminService discountService,
    IProductService productService,
    ICategoryService categoryService,
    ShopTime shopTime,
    TimeProvider timeProvider,
    IValidator<CreateDiscountRequest> createValidator,
    IValidator<UpdateDiscountRequest> updateValidator) : AdminControllerBase
{
    // Which form field shows an error, by error-code prefix (domain and application codes).
    private static readonly Dictionary<string, string> FieldsByErrorCode = new()
    {
        ["Discount.Name"] = nameof(DiscountFormViewModel.Name),
        ["Discount.Type"] = nameof(DiscountFormViewModel.Type),
        ["Discount.Value"] = nameof(DiscountFormViewModel.Value),
        ["Discount.Dates"] = nameof(DiscountFormViewModel.EndsAt),
        ["Discount.Target"] = nameof(DiscountFormViewModel.ProductId),
        ["Product.NotFound"] = nameof(DiscountFormViewModel.ProductId),
        ["Category.NotFound"] = nameof(DiscountFormViewModel.CategoryId),
    };

    [HttpGet]
    public async Task<IActionResult> Index(string? search, DiscountStatus? status, int page = 1, CancellationToken cancellationToken = default)
    {
        var request = new DiscountListRequest { Search = search, Status = status, Page = page };
        var discounts = await discountService.GetPagedAsync(request, cancellationToken);

        return View(new DiscountIndexViewModel { Discounts = discounts, Search = request.Search, Status = status });
    }

    [HttpGet]
    public Task<IActionResult> Create(Guid? productId, Guid? categoryId, CancellationToken cancellationToken)
    {
        // Starts today at midnight, shop time: the most common case ("from today").
        var today = shopTime.ToLocal(timeProvider.GetUtcNow().UtcDateTime).Date;
        var model = new DiscountFormViewModel
        {
            Scope = categoryId is not null && productId is null ? DiscountScope.Category : DiscountScope.Product,
            ProductId = productId,
            CategoryId = categoryId,
            StartsAt = today,
        };
        return FormViewAsync(model, cancellationToken);
    }

    [HttpPost]
    public async Task<IActionResult> Create(DiscountFormViewModel model, CancellationToken cancellationToken)
    {
        var request = new CreateDiscountRequest(
            model.Name ?? string.Empty, model.Type ?? default, model.Value ?? 0, model.Scope ?? default, model.TargetId,
            shopTime.ToUtc(model.StartsAt ?? default), shopTime.ToUtc(model.EndsAt));

        AddValidationErrors(await createValidator.ValidateAsync(request, cancellationToken), model.Scope);
        if (!ModelState.IsValid)
            return await FormViewAsync(model, cancellationToken);

        var result = await discountService.CreateAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error, FieldsByErrorCode);
            return await FormViewAsync(model, cancellationToken);
        }

        SetStatusMessage($"Discount \"{request.Name.Trim()}\" was created.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var result = await discountService.GetByIdAsync(id, cancellationToken);
        if (result.IsFailure)
            return NotFound();

        var discount = result.Value;
        var model = new DiscountFormViewModel
        {
            Name = discount.Name,
            Type = discount.Type,
            Value = discount.Value,
            Scope = discount.Scope,
            ProductId = discount.Scope == DiscountScope.Product ? discount.TargetId : null,
            CategoryId = discount.Scope == DiscountScope.Category ? discount.TargetId : null,
            StartsAt = shopTime.ToLocal(discount.StartsAtUtc),
            EndsAt = shopTime.ToLocal(discount.EndsAtUtc),
            ConcurrencyToken = discount.ConcurrencyToken,
        };
        return await FormViewAsync(model, cancellationToken, discount);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, DiscountFormViewModel model, CancellationToken cancellationToken)
    {
        var request = new UpdateDiscountRequest(
            model.Name ?? string.Empty, model.Type ?? default, model.Value ?? 0, model.Scope ?? default, model.TargetId,
            shopTime.ToUtc(model.StartsAt ?? default), shopTime.ToUtc(model.EndsAt), model.ConcurrencyToken ?? string.Empty);

        AddValidationErrors(await updateValidator.ValidateAsync(request, cancellationToken), model.Scope);
        if (!ModelState.IsValid)
            return await EditViewAsync(id, model, cancellationToken);

        var result = await discountService.UpdateAsync(id, request, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error == DiscountErrors.NotFound)
                return NotFound();

            ModelState.AddResultError(result.Error, FieldsByErrorCode);
            return await EditViewAsync(id, model, cancellationToken);
        }

        SetStatusMessage($"Discount \"{request.Name.Trim()}\" was saved.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public Task<IActionResult> Enable(Guid id, string? returnUrl, CancellationToken cancellationToken) =>
        SetEnabledAsync(id, isEnabled: true, returnUrl, cancellationToken);

    [HttpPost]
    public Task<IActionResult> Disable(Guid id, string? returnUrl, CancellationToken cancellationToken) =>
        SetEnabledAsync(id, isEnabled: false, returnUrl, cancellationToken);

    [HttpGet]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await discountService.GetByIdAsync(id, cancellationToken);
        return result.IsFailure ? NotFound() : View(result.Value);
    }

    [HttpPost, ActionName(nameof(Delete))]
    public async Task<IActionResult> DeleteConfirmed(Guid id, CancellationToken cancellationToken)
    {
        var result = await discountService.DeleteAsync(id, cancellationToken);
        if (result.Error == DiscountErrors.NotFound)
            return NotFound();

        if (result.IsFailure)
            SetErrorMessage(result.Error.Message);
        else
            SetStatusMessage("The discount was deleted. Orders placed with it keep their prices.");

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SetEnabledAsync(Guid id, bool isEnabled, string? returnUrl, CancellationToken cancellationToken)
    {
        var result = await discountService.SetEnabledAsync(id, isEnabled, cancellationToken);
        if (result.Error == DiscountErrors.NotFound)
            return NotFound();

        if (result.IsFailure)
            SetErrorMessage(result.Error.Message);
        else
            SetStatusMessage(isEnabled ? "The discount is switched on." : "The discount is switched off. Prices are back to normal.");

        return RedirectToLocalOrIndex(returnUrl);
    }

    /// <summary>
    /// Validator errors use the request's property names; the form uses its own (TargetId is ProductId or
    /// CategoryId, the dates have no "Utc" suffix).
    /// </summary>
    private void AddValidationErrors(FluentValidation.Results.ValidationResult validation, DiscountScope? scope)
    {
        foreach (var error in validation.Errors)
        {
            error.PropertyName = error.PropertyName switch
            {
                nameof(IDiscountRequest.TargetId) => scope == DiscountScope.Category
                    ? nameof(DiscountFormViewModel.CategoryId)
                    : nameof(DiscountFormViewModel.ProductId),
                nameof(IDiscountRequest.StartsAtUtc) => nameof(DiscountFormViewModel.StartsAt),
                nameof(IDiscountRequest.EndsAtUtc) => nameof(DiscountFormViewModel.EndsAt),
                _ => error.PropertyName,
            };
        }

        ModelState.AddValidationErrors(validation);
    }

    private async Task<IActionResult> EditViewAsync(Guid id, DiscountFormViewModel model, CancellationToken cancellationToken)
    {
        var current = await discountService.GetByIdAsync(id, cancellationToken);
        if (current.IsFailure)
            return NotFound();

        return await FormViewAsync(model, cancellationToken, current.Value, nameof(Edit));
    }

    private async Task<IActionResult> FormViewAsync(
        DiscountFormViewModel model, CancellationToken cancellationToken, DiscountResponse? current = null, string? viewName = null)
    {
        model.Products = await productService.GetOptionsAsync(cancellationToken);
        model.Categories = await categoryService.GetOptionsAsync(cancellationToken);
        model.TimeZoneName = shopTime.ZoneName;
        if (current is not null)
        {
            model.Current = current;
            model.Audit = new AuditInfoViewModel(current.Id, current.CreatedAtUtc, current.UpdatedAtUtc);
        }

        return View(viewName, model);
    }
}
