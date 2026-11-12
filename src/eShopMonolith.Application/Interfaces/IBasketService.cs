using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The signed-in customer's basket. <c>userId</c> is the Identity user.</summary>
public interface IBasketService
{
    /// <summary>The basket with current names, prices and stock; lines that block checkout carry a problem.</summary>
    Task<BasketResponse> GetAsync(string userId, CancellationToken cancellationToken = default);

    Task<int> GetItemCountAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Adds units of an active product, as long as the basket does not ask for more than is in stock.</summary>
    Task<Result> AddAsync(string userId, Guid productId, int quantity, CancellationToken cancellationToken = default);

    Task<Result> ChangeQuantityAsync(string userId, Guid productId, int quantity, CancellationToken cancellationToken = default);

    Task<Result> RemoveAsync(string userId, Guid productId, CancellationToken cancellationToken = default);
}
