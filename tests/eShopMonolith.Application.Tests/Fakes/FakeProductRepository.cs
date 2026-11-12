using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

internal sealed class FakeProductRepository : FakeRepository<Product>, IProductRepository
{
    public const string ValidToken = "AAAAAAAAB9E="; // any base64 value

    public Task<ProductResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Covered by the integration tests.");

    public bool TrySetConcurrencyToken(Product product, string concurrencyToken)
    {
        try
        {
            Convert.FromBase64String(concurrencyToken);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
