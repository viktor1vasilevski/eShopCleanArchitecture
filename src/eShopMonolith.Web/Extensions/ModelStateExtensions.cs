using eShopMonolith.Application.Responses.Shared;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace eShopMonolith.Web.Extensions;

public static class ModelStateExtensions
{
    /// <summary>
    /// Copies FluentValidation errors into ModelState, skipping fields that already have an error
    /// (e.g. from DataAnnotations), so the same problem is not shown twice.
    /// </summary>
    public static void AddValidationErrors(this ModelStateDictionary modelState, ValidationResult validation)
    {
        foreach (var error in validation.Errors)
        {
            if (modelState[error.PropertyName]?.Errors.Count is not > 0)
                modelState.AddModelError(error.PropertyName, error.ErrorMessage);
        }
    }

    /// <summary>
    /// Shows a failed <see cref="Result"/> on the form. If the error code starts with one of the prefixes in
    /// <paramref name="fieldsByCodePrefix"/>, the message is shown next to that field; otherwise at the top of the form.
    /// </summary>
    public static void AddResultError(
        this ModelStateDictionary modelState,
        Error error,
        IReadOnlyDictionary<string, string>? fieldsByCodePrefix = null)
    {
        var field = fieldsByCodePrefix?
            .FirstOrDefault(pair => error.Code.StartsWith(pair.Key, StringComparison.Ordinal))
            .Value;

        modelState.AddModelError(field ?? string.Empty, error.Message);
    }
}
