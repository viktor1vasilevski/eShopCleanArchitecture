using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Web.Areas.Admin.Models;
using eShopMonolith.Web.Areas.Admin.Models.Products;
using eShopMonolith.Web.Extensions;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

public sealed class ProductsController(
    IProductService productService,
    IProductImageService imageService,
    ICategoryService categoryService,
    IValidator<CreateProductRequest> createValidator,
    IValidator<UpdateProductRequest> updateValidator) : AdminControllerBase
{
    public const string StatusActive = "active";
    public const string StatusInactive = "inactive";

    /// <summary>
    /// Upper limit for the whole upload request. Larger than the image limit (2 MB) on purpose: a file a bit too
    /// large still reaches the app and gets a clear "too large" message instead of a bare 413 error.
    /// </summary>
    public const long MaxImageRequestBytes = 10 * 1024 * 1024;

    // Which form field shows an error, by error-code prefix (domain and application codes).
    private static readonly Dictionary<string, string> FieldsByErrorCode = new()
    {
        ["Product.Name"] = nameof(ProductFormViewModel.Name),
        ["Product.Description"] = nameof(ProductFormViewModel.Description),
        ["Product.Category"] = nameof(ProductFormViewModel.CategoryId),
        ["Category.NotFound"] = nameof(ProductFormViewModel.CategoryId),
        ["Price."] = nameof(ProductFormViewModel.Price),
        ["Stock."] = nameof(ProductFormViewModel.Stock),
    };

    [HttpGet]
    public async Task<IActionResult> Index(
        string? search, Guid? categoryId, string? status, int page = 1, CancellationToken cancellationToken = default)
    {
        var isActive = status switch
        {
            StatusActive => true,
            StatusInactive => false,
            _ => (bool?)null,
        };

        var request = new ProductListRequest { Search = search, CategoryId = categoryId, IsActive = isActive, Page = page };
        var products = await productService.GetPagedAsync(request, cancellationToken);
        var categories = await categoryService.GetOptionsAsync(cancellationToken);

        return View(new ProductIndexViewModel
        {
            Products = products,
            Categories = categories,
            Search = request.Search,
            CategoryId = categoryId,
            Status = isActive is null ? null : status,
        });
    }

    [HttpGet]
    public Task<IActionResult> Create(Guid? categoryId, CancellationToken cancellationToken) =>
        FormViewAsync(new ProductFormViewModel { CategoryId = categoryId, Stock = 0 }, cancellationToken);

    [HttpPost]
    public async Task<IActionResult> Create(ProductFormViewModel model, CancellationToken cancellationToken)
    {
        var request = new CreateProductRequest(
            model.Name ?? string.Empty, model.Description, model.Price ?? 0, model.Stock ?? 0, model.CategoryId ?? Guid.Empty);

        ModelState.AddValidationErrors(await createValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return await FormViewAsync(model, cancellationToken);

        var result = await productService.CreateAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.AddResultError(result.Error, FieldsByErrorCode);
            return await FormViewAsync(model, cancellationToken);
        }

        // To the edit page, where the image can be added (an image needs an existing product).
        SetStatusMessage($"Product \"{request.Name.Trim()}\" was created. You can add an image now.");
        return RedirectToAction(nameof(Edit), new { id = result.Value });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var result = await productService.GetByIdAsync(id, cancellationToken);
        if (result.IsFailure)
            return NotFound();

        var product = result.Value;
        var model = new ProductFormViewModel
        {
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            Stock = product.Stock,
            CategoryId = product.CategoryId,
            ConcurrencyToken = product.ConcurrencyToken,
        };
        return await FormViewAsync(model, cancellationToken, product);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, ProductFormViewModel model, CancellationToken cancellationToken)
    {
        var request = new UpdateProductRequest(
            model.Name ?? string.Empty, model.Description, model.Price ?? 0, model.Stock ?? 0,
            model.CategoryId ?? Guid.Empty, model.ConcurrencyToken ?? string.Empty);

        ModelState.AddValidationErrors(await updateValidator.ValidateAsync(request, cancellationToken));
        if (!ModelState.IsValid)
            return await EditViewAsync(id, model, cancellationToken);

        var result = await productService.UpdateAsync(id, request, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error == CatalogErrors.ProductNotFound)
                return NotFound();

            // On a conflict the user's input is kept, but the old token too: saving again keeps failing
            // until they reload and see the other person's change.
            ModelState.AddResultError(result.Error, FieldsByErrorCode);
            return await EditViewAsync(id, model, cancellationToken);
        }

        SetStatusMessage($"Product \"{request.Name.Trim()}\" was saved.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public Task<IActionResult> Activate(Guid id, string? returnUrl, CancellationToken cancellationToken) =>
        SetActiveAsync(id, isActive: true, returnUrl, cancellationToken);

    [HttpPost]
    public Task<IActionResult> Deactivate(Guid id, string? returnUrl, CancellationToken cancellationToken) =>
        SetActiveAsync(id, isActive: false, returnUrl, cancellationToken);

    private async Task<IActionResult> SetActiveAsync(Guid id, bool isActive, string? returnUrl, CancellationToken cancellationToken)
    {
        var result = await productService.SetActiveAsync(id, isActive, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error == CatalogErrors.ProductNotFound)
                return NotFound();

            SetErrorMessage(result.Error.Message);
        }
        else
        {
            SetStatusMessage(isActive
                ? "The product is now visible in the shop."
                : "The product is now hidden from the shop.");
        }

        return RedirectToLocalOrIndex(returnUrl);
    }

    [HttpPost]
    [RequestSizeLimit(MaxImageRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImageRequestBytes)]
    public async Task<IActionResult> UploadImage(Guid id, IFormFile? image, CancellationToken cancellationToken)
    {
        if (image is null || image.Length == 0)
        {
            SetErrorMessage("Choose an image file to upload.");
            return RedirectToAction(nameof(Edit), new { id });
        }

        // The file name and content type sent by the browser are ignored; the service checks the bytes.
        await using var content = image.OpenReadStream();
        var result = await imageService.UploadAsync(id, content, concurrencyToken: null, cancellationToken);
        if (result.Error == CatalogErrors.ProductNotFound)
            return NotFound();

        if (result.IsFailure)
            SetErrorMessage(result.Error.Message);
        else
            SetStatusMessage("The image was saved.");

        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> RemoveImage(Guid id, CancellationToken cancellationToken)
    {
        var result = await imageService.RemoveAsync(id, concurrencyToken: null, cancellationToken);
        if (result.Error == CatalogErrors.ProductNotFound)
            return NotFound();

        if (result.IsFailure)
            SetErrorMessage(result.Error.Message);
        else
            SetStatusMessage("The image was removed.");

        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Re-shows the edit form with the user's input plus the read-only details from the database.</summary>
    private async Task<IActionResult> EditViewAsync(Guid id, ProductFormViewModel model, CancellationToken cancellationToken)
    {
        var current = await productService.GetByIdAsync(id, cancellationToken);
        if (current.IsFailure)
            return NotFound();

        return await FormViewAsync(model, cancellationToken, current.Value, nameof(Edit));
    }

    private async Task<IActionResult> FormViewAsync(
        ProductFormViewModel model, CancellationToken cancellationToken, ProductResponse? current = null, string? viewName = null)
    {
        model.Categories = await categoryService.GetOptionsAsync(cancellationToken);
        if (current is not null)
        {
            model.IsActive = current.IsActive;
            model.ProductId = current.Id;
            model.ImageId = current.ImageId;
            model.Audit = new AuditInfoViewModel(current.Id, current.CreatedAtUtc, current.UpdatedAtUtc);
        }

        return View(viewName, model);
    }
}
