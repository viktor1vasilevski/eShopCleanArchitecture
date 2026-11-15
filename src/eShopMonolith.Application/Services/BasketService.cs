using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Services;

/// <summary>
/// The customer's basket. Names, prices and stock are read through <c>BasketItem.Product</c> in the same query;
/// eShopAzure asked the Catalog module for snapshots and merged them in memory.
/// </summary>
internal sealed class BasketService(
    IBasketRepository baskets,
    IRepository<Product> products,
    IRepository<Customer> customers,
    IProductPricing pricing,
    IUnitOfWork unitOfWork) : IBasketService
{
    public async Task<BasketResponse> GetAsync(string userId, CancellationToken cancellationToken = default)
    {
        var rows = await baskets.FirstOrDefaultAsync(
            b => b.Items
                .OrderBy(i => i.Id)
                .Select(i => new BasketRow(
                    i.ProductId,
                    i.Product.CategoryId,
                    i.Product.Name.Value,
                    // Images of hidden products are not served to customers.
                    i.Product.IsActive && i.Product.Image != null ? i.Product.Image.ImageId : null,
                    i.Product.Price.Value,
                    i.Quantity.Value,
                    i.Product.Stock.Value,
                    i.Product.IsActive))
                .ToList(),
            filter: b => b.Customer.UserId == userId,
            cancellationToken: cancellationToken);

        if (rows is null)
            return BasketResponse.Empty;

        // The current discounts, one query for the whole basket.
        var prices = await pricing.QuoteAsync(
            rows.Select(r => new ProductPriceInput(r.ProductId, r.CategoryId, r.ListPrice)).ToList(), cancellationToken);

        return new BasketResponse(rows
            .Select(r =>
            {
                var price = prices[r.ProductId];
                return new BasketLineResponse(
                    r.ProductId, r.Name, r.ImageId, price.FinalPrice, price.ListPrice, price.DiscountName, price.DiscountLabel,
                    r.Quantity, r.Stock, r.IsAvailable);
            })
            .ToList());
    }

    private sealed record BasketRow(
        Guid ProductId, Guid CategoryId, string Name, Guid? ImageId, decimal ListPrice, int Quantity, int Stock, bool IsAvailable);

    /// <summary>The number of units in the basket; 0 when the customer has no basket (the default of <c>int</c>).</summary>
    public Task<int> GetItemCountAsync(string userId, CancellationToken cancellationToken = default) =>
        baskets.FirstOrDefaultAsync(
            b => b.Items.Sum(i => i.Quantity.Value),
            filter: b => b.Customer.UserId == userId,
            cancellationToken: cancellationToken);

    public async Task<Result> AddAsync(string userId, Guid productId, int quantity, CancellationToken cancellationToken = default)
    {
        var product = await products.GetByIdAsync(productId, cancellationToken);
        if (product is null)
            return Result.Failure(OrderErrors.ProductNotAvailable);

        var basket = await baskets.GetForCustomerAsync(userId, cancellationToken);
        if (basket is null)
        {
            var customer = await customers.FindAsync(c => c.UserId == userId, cancellationToken);
            if (customer is null)
                return Result.Failure(AccountErrors.NotACustomer);

            basket = Basket.Create(customer);
            baskets.Add(basket);
        }

        // The domain refuses a hidden product and too many lines.
        var added = DomainResult.Try(() => basket.AddItem(product, quantity));
        if (added.IsFailure)
            return added;

        // A friendly early check; the real guarantee is the stock rule at checkout.
        var wanted = basket.Items.Single(i => i.ProductId == productId).Quantity.Value;
        if (wanted > product.Stock.Value)
            return Result.Failure(OrderErrors.NotEnoughStock(product.Name.Value, product.Stock.Value));

        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result> ChangeQuantityAsync(string userId, Guid productId, int quantity, CancellationToken cancellationToken = default)
    {
        var basket = await baskets.GetForCustomerAsync(userId, cancellationToken);
        if (basket is null)
            return Result.Failure(OrderErrors.BasketEmpty);

        var changed = DomainResult.Try(() => basket.ChangeQuantity(productId, quantity));
        if (changed.IsFailure)
            return changed;

        var product = basket.Items.Single(i => i.ProductId == productId).Product;
        if (product.IsActive && quantity > product.Stock.Value)
            return Result.Failure(OrderErrors.NotEnoughStock(product.Name.Value, product.Stock.Value));

        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result> RemoveAsync(string userId, Guid productId, CancellationToken cancellationToken = default)
    {
        var basket = await baskets.GetForCustomerAsync(userId, cancellationToken);
        if (basket is null)
            return Result.Success();

        basket.RemoveItem(productId);
        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
