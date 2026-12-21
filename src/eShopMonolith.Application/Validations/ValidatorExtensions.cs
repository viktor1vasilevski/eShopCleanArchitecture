using eShopMonolith.Application.Responses.Shared;
using FluentValidation;

namespace eShopMonolith.Application.Validations;

public static class ValidatorExtensions
{
    /// <summary>The first step of a use case: <c>null</c> when the request is valid.</summary>
    public static async Task<ValidationError?> CheckAsync<T>(
        this IValidator<T> validator, T request, CancellationToken cancellationToken = default)
    {
        var result = await validator.ValidateAsync(request, cancellationToken);
        return result.IsValid
            ? null
            : new ValidationError([.. result.Errors.Select(e => new FieldError(e.PropertyName, e.ErrorMessage))]);
    }
}
