using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Areas.Admin.Models;
using eShopMonolith.Web.Areas.Admin.Models.Products;
using eShopMonolith.Web.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

public sealed class ProductsController(
    IProductService productService,
    IProductImageService imageService,
    ICategoryService categoryService) : AdminControllerBase
{
    public const string StatusActive = "active";
    public const string StatusInactive = "inactive";

    /// <summary>
    /// Larger than the image limit on purpose: a file a bit too large gets a clear message instead of a bare 413.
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
        ["ProductImage."] = nameof(ProductFormViewModel.Image),
    };

    private static readonly Dictionary<string, string> AddStockFields = new() { ["Stock."] = nameof(AddStockViewModel.Quantity) };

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
    [RequestSizeLimit(MaxImageRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImageRequestBytes)]
    public async Task<IActionResult> Create(ProductFormViewModel model, CancellationToken cancellationToken)
    {
        await StageFormImageAsync(model, cancellationToken);
        var request = new CreateProductRequest(
            model.Name ?? string.Empty, model.Description, model.Price ?? 0, model.Stock ?? 0, model.CategoryId ?? Guid.Empty,
            model.StagedImageId);

        if (!ModelState.IsValid)
            return await FormViewAsync(model, cancellationToken);

        var result = await productService.CreateAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            AddResultError(model, result.Error);
            return await FormViewAsync(model, cancellationToken);
        }

        SetStatusMessage($"Product \"{request.Name.Trim()}\" was created.");
        return RedirectToAction(nameof(Index));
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
    [RequestSizeLimit(MaxImageRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImageRequestBytes)]
    public async Task<IActionResult> Edit(Guid id, ProductFormViewModel model, CancellationToken cancellationToken)
    {
        await StageFormImageAsync(model, cancellationToken);
        var request = new UpdateProductRequest(
            model.Name ?? string.Empty, model.Description, model.Price ?? 0, model.Stock ?? 0,
            model.CategoryId ?? Guid.Empty, model.ConcurrencyToken ?? string.Empty, model.StagedImageId, model.RemoveImage);

        if (!ModelState.IsValid)
            return await EditViewAsync(id, model, cancellationToken);

        var result = await productService.UpdateAsync(id, request, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error == CatalogErrors.ProductNotFound)
                return NotFound();

            // On a conflict the user's input is kept, but the old token too: saving again keeps failing
            // until they reload and see the other person's change.
            AddResultError(model, result.Error);
            return await EditViewAsync(id, model, cancellationToken);
        }

        SetStatusMessage($"Product \"{request.Name.Trim()}\" was saved.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public Task<IActionResult> AddStock(Guid id, string? returnUrl, CancellationToken cancellationToken) =>
        AddStockViewAsync(id, new AddStockViewModel { ReturnUrl = returnUrl }, cancellationToken);

    [HttpPost]
    public async Task<IActionResult> AddStock(Guid id, AddStockViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return await AddStockViewAsync(id, model, cancellationToken);

        var request = new AddStockRequest(model.Quantity ?? 0);
        var result = await productService.AddStockAsync(id, request, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error == CatalogErrors.ProductNotFound)
                return NotFound();

            ModelState.AddResultError(result.Error, AddStockFields);
            return await AddStockViewAsync(id, model, cancellationToken);
        }

        SetStatusMessage($"Added {request.Quantity} to \"{result.Value.ProductName}\". {result.Value.Stock} in stock now.");
        return RedirectToLocalOrIndex(model.ReturnUrl);
    }

    private async Task<IActionResult> AddStockViewAsync(Guid id, AddStockViewModel model, CancellationToken cancellationToken)
    {
        var product = await productService.GetByIdAsync(id, cancellationToken);
        if (product.IsFailure)
            return NotFound();

        model.ProductName = product.Value.Name;
        model.CurrentStock = product.Value.Stock;
        return View(nameof(AddStock), model);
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

    /// <summary>
    /// Called by product-image.js as soon as a file is chosen. The answer is JSON: the id the form sends with Save and
    /// the address of the preview.
    /// </summary>
    [HttpPost]
    [RequestSizeLimit(MaxImageRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImageRequestBytes)]
    public async Task<IActionResult> StageImage(IFormFile? image, CancellationToken cancellationToken)
    {
        if (image is null || image.Length == 0)
            return BadRequest(new StageImageError("Choose an image file."));

        await using var content = image.OpenReadStream();
        var result = await imageService.StageAsync(content, cancellationToken);
        if (result.IsFailure)
            return BadRequest(new StageImageError(result.Error.Message));

        return Ok(new StageImageResult(result.Value, Url.Action(nameof(StagedImage), new { id = result.Value })!));
    }

    [HttpGet]
    public async Task<IActionResult> StagedImage(Guid id, CancellationToken cancellationToken)
    {
        var result = await imageService.GetStagedAsync(id, cancellationToken);
        if (result.IsFailure)
            return NotFound();

        // Not yet part of any product: nothing may keep a copy.
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        return File(result.Value.Content, result.Value.ContentType);
    }

    /// <summary>
    /// Without JavaScript the file arrives with Save: it is staged first, so from here on both ways are the same and a
    /// form error keeps the image.
    /// </summary>
    private async Task StageFormImageAsync(ProductFormViewModel model, CancellationToken cancellationToken)
    {
        if (model.Image is not { Length: > 0 } file)
            return;

        await using var content = file.OpenReadStream();
        var result = await imageService.StageAsync(content, cancellationToken);
        if (result.IsSuccess)
            SetStagedImage(model, result.Value);
        else
            ModelState.AddModelError(nameof(ProductFormViewModel.Image), result.Error.Message);
    }

    private void AddResultError(ProductFormViewModel model, Error error)
    {
        ModelState.AddResultError(error, FieldsByErrorCode);
        if (error == CatalogErrors.StagedImageNotFound)
            SetStagedImage(model, null);
    }

    /// <summary>The hidden field shows the posted value unless it is removed from the model state.</summary>
    private void SetStagedImage(ProductFormViewModel model, Guid? stagedImageId)
    {
        model.StagedImageId = stagedImageId;
        ModelState.Remove(nameof(ProductFormViewModel.StagedImageId));
    }

    private sealed record StageImageResult(Guid StagedImageId, string PreviewUrl);

    private sealed record StageImageError(string Error);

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
