using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Responses.Shared;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Identity;

internal static class IdentityResultExtensions
{
    /// <summary>
    /// For a change with no input that Identity could refuse: only somebody else's change at the same time is expected;
    /// anything else is a bug and must be seen.
    /// </summary>
    public static Result ToResult(this IdentityResult result)
    {
        if (result.Succeeded)
            return Result.Success();

        return result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
            ? Result.Failure(CommonErrors.ConcurrencyConflict)
            : throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
