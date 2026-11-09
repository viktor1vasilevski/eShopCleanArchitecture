using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Responses.Discount;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Services;

namespace eShopMonolith.Application.Services;

internal sealed class ProductPricing(IRepository<Discount> discounts, TimeProvider timeProvider) : IProductPricing
{
    public async Task<IReadOnlyDictionary<Guid, PriceQuote>> QuoteAsync(
        IReadOnlyCollection<ProductPriceInput> products, CancellationToken cancellationToken = default)
    {
        if (products.Count == 0)
            return new Dictionary<Guid, PriceQuote>();

        // "Now" from TimeProvider, so tests can move the clock (scheduled -> active -> expired).
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var productIds = products.Select(p => p.ProductId).Distinct().ToList();
        var categoryIds = products.Select(p => p.CategoryId).Distinct().ToList();

        // One query for the whole page: the discounts active now for any of these products or their categories.
        var active = await discounts.GetAsync(
            d => d,
            filter: d => d.IsEnabled && d.StartsAtUtc <= utcNow && (d.EndsAtUtc == null || d.EndsAtUtc > utcNow)
                && ((d.ProductId != null && productIds.Contains(d.ProductId.Value))
                    || (d.CategoryId != null && categoryIds.Contains(d.CategoryId.Value))),
            cancellationToken: cancellationToken);

        return products
            .DistinctBy(p => p.ProductId)
            .ToDictionary(
                p => p.ProductId,
                p => PriceCalculator.Quote(p.ListPrice, p.ProductId, p.CategoryId, active, utcNow));
    }
}

internal sealed class DiscountAdminService(
    IDiscountRepository discounts,
    IRepository<Product> products,
    IRepository<Category> categories,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IDiscountAdminService
{
    public Task<PagedResult<DiscountListItemResponse>> GetPagedAsync(DiscountListRequest request, CancellationToken cancellationToken = default)
    {
        var utcNow = UtcNow;
        var search = request.Search;
        var status = request.Status;

        return discounts.GetPagedAsync(
            request,
            // The target's name through the navigation; the status with the same rules as Discount.GetStatus, in SQL.
            d => new DiscountListItemResponse(
                d.Id,
                d.Name.Value,
                d.Type,
                d.Value,
                d.Scope,
                d.ProductId ?? d.CategoryId ?? Guid.Empty,
                d.Product != null ? d.Product.Name.Value : d.Category != null ? d.Category.Name.Value : string.Empty,
                d.StartsAtUtc,
                d.EndsAtUtc,
                !d.IsEnabled ? DiscountStatus.Disabled
                    : d.StartsAtUtc > utcNow ? DiscountStatus.Scheduled
                    : d.EndsAtUtc != null && d.EndsAtUtc <= utcNow ? DiscountStatus.Expired
                    : DiscountStatus.Active),
            filter: d => (search == null || d.Name.Value.Contains(search))
                && (status == null
                    || (status == DiscountStatus.Disabled && !d.IsEnabled)
                    || (status == DiscountStatus.Scheduled && d.IsEnabled && d.StartsAtUtc > utcNow)
                    || (status == DiscountStatus.Active && d.IsEnabled && d.StartsAtUtc <= utcNow && (d.EndsAtUtc == null || d.EndsAtUtc > utcNow))
                    || (status == DiscountStatus.Expired && d.IsEnabled && d.StartsAtUtc <= utcNow && d.EndsAtUtc != null && d.EndsAtUtc <= utcNow)),
            orderBy: q => q.OrderByDescending(d => d.StartsAtUtc).ThenBy(d => d.Id),
            cancellationToken);
    }

    public async Task<Result<DiscountResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var discount = await discounts.GetForEditAsync(id, UtcNow, cancellationToken);
        return discount is null ? Result.Failure<DiscountResponse>(DiscountErrors.NotFound) : Result.Success(discount);
    }

    public async Task<Result<Guid>> CreateAsync(CreateDiscountRequest request, CancellationToken cancellationToken = default)
    {
        var target = await LoadTargetAsync(request.Scope, request.TargetId, cancellationToken);
        if (target.IsFailure)
            return Result.Failure<Guid>(target.Error);

        var (product, category) = target.Value;
        var created = DomainResult.Try(() => Discount.Create(
            request.Name, request.Type, request.Value, product, category, request.StartsAtUtc, request.EndsAtUtc));
        if (created.IsFailure)
            return Result.Failure<Guid>(created.Error);

        discounts.Add(created.Value);
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsSuccess ? Result.Success(created.Value.Id) : Result.Failure<Guid>(saved.Error);
    }

    public async Task<Result> UpdateAsync(Guid id, UpdateDiscountRequest request, CancellationToken cancellationToken = default)
    {
        var discount = await discounts.GetByIdAsync(id, cancellationToken);
        if (discount is null)
            return Result.Failure(DiscountErrors.NotFound);

        // A token that cannot be read cannot match the stored version either.
        if (!discounts.TrySetConcurrencyToken(discount, request.ConcurrencyToken))
            return Result.Failure(CommonErrors.ConcurrencyConflict);

        var target = await LoadTargetAsync(request.Scope, request.TargetId, cancellationToken);
        if (target.IsFailure)
            return target;

        var (product, category) = target.Value;
        var changed = DomainResult.Try(() => discount.Update(
            request.Name, request.Type, request.Value, product, category, request.StartsAtUtc, request.EndsAtUtc));
        if (changed.IsFailure)
            return changed;

        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result> SetEnabledAsync(Guid id, bool isEnabled, CancellationToken cancellationToken = default)
    {
        var discount = await discounts.GetByIdAsync(id, cancellationToken);
        if (discount is null)
            return Result.Failure(DiscountErrors.NotFound);

        if (isEnabled)
            discount.Enable();
        else
            discount.Disable();

        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var discount = await discounts.GetByIdAsync(id, cancellationToken);
        if (discount is null)
            return Result.Failure(DiscountErrors.NotFound);

        discounts.Remove(discount);
        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>Loads the product or the category the discount is for – the entity itself, for the navigation.</summary>
    private async Task<Result<(Product? Product, Category? Category)>> LoadTargetAsync(
        DiscountScope scope, Guid targetId, CancellationToken cancellationToken)
    {
        switch (scope)
        {
            case DiscountScope.Product:
                var product = await products.GetByIdAsync(targetId, cancellationToken);
                return product is null
                    ? Result.Failure<(Product?, Category?)>(CatalogErrors.ProductNotFound)
                    : Result.Success<(Product?, Category?)>((product, null));
            case DiscountScope.Category:
                var category = await categories.GetByIdAsync(targetId, cancellationToken);
                return category is null
                    ? Result.Failure<(Product?, Category?)>(CatalogErrors.CategoryNotFound)
                    : Result.Success<(Product?, Category?)>((null, category));
            default:
                return Result.Failure<(Product?, Category?)>(
                    new Error(Domain.Exceptions.DomainErrorCodes.DiscountTargetRequired, "Choose a product or a category."));
        }
    }
}
