using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Adds the row version, a shadow property the domain does not know.</summary>
public interface IProductRepository : IRepository<Product>
{
    /// <summary>Including the concurrency token.</summary>
    Task<ProductResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The version the user was editing: saving fails if someone else saved meanwhile. <c>false</c> for an unreadable
    /// token.
    /// </summary>
    bool TrySetConcurrencyToken(Product product, string concurrencyToken);
}
