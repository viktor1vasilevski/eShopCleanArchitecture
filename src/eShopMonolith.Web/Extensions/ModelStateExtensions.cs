using eShopMonolith.Application.Responses.Shared;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace eShopMonolith.Web.Extensions;

public static class ModelStateExtensions
{
    /// <summary>
    /// A <see cref="ValidationError"/> goes next to its fields; any other error next to the field whose prefix its code
    /// has, otherwise at the top of the form.
    /// </summary>
    /// <param name="formField">
    /// For a form whose names differ from the request's: the form field of a request property, <c>""</c> for the top.
    /// </param>
    public static void AddResultError(
        this ModelStateDictionary modelState,
        Error error,
        IReadOnlyDictionary<string, string>? fieldsByCodePrefix = null,
        Func<string, string>? formField = null)
    {
        if (error is ValidationError validation)
        {
            AddFieldErrors(modelState, validation, formField);
            return;
        }

        var field = fieldsByCodePrefix?
            .FirstOrDefault(pair => error.Code.StartsWith(pair.Key, StringComparison.Ordinal))
            .Value;

        modelState.AddModelError(field ?? string.Empty, error.Message);
    }

    /// <summary>The first message per field: a validator may report several, one is enough to fix.</summary>
    private static void AddFieldErrors(ModelStateDictionary modelState, ValidationError validation, Func<string, string>? formField)
    {
        foreach (var error in validation.Fields)
        {
            var field = formField?.Invoke(error.Field) ?? error.Field;
            if (modelState[field]?.Errors.Count is not > 0)
                modelState.AddModelError(field, error.Message);
        }
    }
}
