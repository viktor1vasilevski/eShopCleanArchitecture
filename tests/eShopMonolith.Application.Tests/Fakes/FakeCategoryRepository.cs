using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>
/// The generic fake plus the concurrency token. A token is "stale" when it is listed in <see cref="StaleTokens"/> – the
/// unit of work then reports the conflict, as the database would.
/// </summary>
internal sealed class FakeCategoryRepository(FakeUnitOfWork unitOfWork) : FakeRepository<Category>, ICategoryRepository
{
    public const string ValidToken = "AAAAAAAAB9E="; // any base64 value

    public HashSet<string> StaleTokens { get; } = [];

    public Task<CategoryResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Covered by the integration tests.");

    public bool TrySetConcurrencyToken(Category category, string concurrencyToken)
    {
        try
        {
            Convert.FromBase64String(concurrencyToken);
        }
        catch (FormatException)
        {
            return false;
        }

        if (StaleTokens.Contains(concurrencyToken))
            unitOfWork.NextResult = Result.Failure(CommonErrors.ConcurrencyConflict);
        return true;
    }
}
