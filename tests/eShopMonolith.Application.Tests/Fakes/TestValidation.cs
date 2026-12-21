using eShopMonolith.Application.Responses.Shared;
using FluentValidation;

namespace eShopMonolith.Application.Tests.Fakes;

internal static class TestValidation
{
    /// <summary>
    /// The real validator, or one without rules: <c>validate: false</c> lets a test reach the domain, the second line
    /// of defence behind the validator.
    /// </summary>
    public static IValidator<T> Use<T>(IValidator<T> validator, bool validate) =>
        validate ? validator : new InlineValidator<T>();

    /// <summary>The use case refused the request with a <see cref="ValidationError"/> naming <paramref name="field"/>.</summary>
    public static void AssertInvalid(Result result, string field)
    {
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Contains(error.Fields, f => f.Field == field);
    }
}
