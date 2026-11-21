using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Web.Areas.Admin.Models;
using eShopMonolith.Web.Areas.Admin.Models.Categories;
using eShopMonolith.Web.Extensions;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

public sealed class CategoriesController(
    ICategoryService categoryService,
    IValidator<CreateCategoryRequest> createValidator,
    IValidator<UpdateCategoryRequest> updateValidator) : AdminControllerBase
{
    // Which form field shows an error, by error-code prefix (domain and application codes).
    private static readonly Dictionary<string, string> FieldsByErrorCode = new()
    {
        ["Category.Name"] = nameof(CategoryFormViewModel.Name),
        ["Category.Description"] = nameof(CategoryFormViewModel.Description),
    };

    [HttpGet]
    public async Task<IActionResult> Index(string? search, int page = 1, CancellationToken cancellationToken = default)
    {
        var request = new CategoryListRequest { Search = search, Page = page };
        var categories = await categoryService.GetPagedAsync(request, cancellationToken);

        return View(new CategoryIndexViewModel { Categories = categories, Search = request.Search });
    }

    [HttpGet]
    public IActionResult Create() => View(new CategoryFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(CategoryFormViewModel model, CancellationToken cancellationToken)
    {
        var request = new CreateCategoryRequest(model.Name ?? string.Empty, model.Description);
        ModelState.AddValidationErrors(await createValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return View(model);

        var result = await categoryService.CreateAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error, FieldsByErrorCode);
            return View(model);
        }

        SetStatusMessage($"Category \"{request.Name.Trim()}\" was created.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var result = await categoryService.GetByIdAsync(id, cancellationToken);
        return result.IsFailure ? NotFound() : View(ToForm(result.Value));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, CategoryFormViewModel model, CancellationToken cancellationToken)
    {
        var request = new UpdateCategoryRequest(model.Name ?? string.Empty, model.Description, model.ConcurrencyToken ?? string.Empty);
        ModelState.AddValidationErrors(await updateValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return await EditViewAsync(id, model, cancellationToken);

        var result = await categoryService.UpdateAsync(id, request, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error == CatalogErrors.CategoryNotFound)
                return NotFound();

            // As for products: on a conflict the user's input is kept, but the old token too – saving again keeps
            // failing until they reload and see the other person's change.
            ModelState.AddResultError(result.Error, FieldsByErrorCode);
            return await EditViewAsync(id, model, cancellationToken);
        }

        SetStatusMessage($"Category \"{request.Name.Trim()}\" was saved.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Confirmation page. Deleting is a POST, so a link or a crawler can never delete anything.</summary>
    [HttpGet]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await categoryService.GetByIdAsync(id, cancellationToken);
        return result.IsFailure ? NotFound() : View(result.Value);
    }

    [HttpPost]
    [ActionName(nameof(Delete))]
    public async Task<IActionResult> DeleteConfirmed(Guid id, CancellationToken cancellationToken)
    {
        var category = await categoryService.GetByIdAsync(id, cancellationToken);
        if (category.IsFailure)
            return NotFound();

        var result = await categoryService.DeleteAsync(id, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error == CatalogErrors.CategoryNotFound)
                return NotFound();

            SetErrorMessage(result.Error.Message);
            return RedirectToAction(nameof(Index));
        }

        SetStatusMessage($"Category \"{category.Value.Name}\" was deleted.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Re-shows the edit form with the user's input plus the read-only details from the database.</summary>
    private async Task<IActionResult> EditViewAsync(Guid id, CategoryFormViewModel model, CancellationToken cancellationToken)
    {
        var current = await categoryService.GetByIdAsync(id, cancellationToken);
        if (current.IsFailure)
            return NotFound();

        model.Audit = ToForm(current.Value).Audit;
        return View(nameof(Edit), model);
    }

    private static CategoryFormViewModel ToForm(CategoryResponse category) => new()
    {
        Name = category.Name,
        Description = category.Description,
        ConcurrencyToken = category.ConcurrencyToken,
        Audit = new AuditInfoViewModel(category.Id, category.CreatedAtUtc, category.UpdatedAtUtc),
    };
}
