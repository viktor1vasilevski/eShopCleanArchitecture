namespace eShopMonolith.Application.Responses.Shared;

/// <summary>
/// The request breaks its validator's rules. A use case checks its own request first, so every entrance gets this
/// back and only has to show it: next to the form fields, or as lines of a tool error.
/// </summary>
public sealed record ValidationError : Error
{
    public const string ErrorCode = "Validation.Failed";

    public ValidationError(IReadOnlyList<FieldError> fields)
        : base(ErrorCode, string.Join(" ", fields.Select(f => f.Message).Distinct()))
    {
        if (fields.Count == 0)
            throw new ArgumentException("A validation error needs at least one field error.", nameof(fields));

        Fields = fields;
    }

    /// <summary>In the validator's order; a field may appear more than once.</summary>
    public IReadOnlyList<FieldError> Fields { get; }
}

/// <param name="Field">The request's property name, e.g. <c>Price</c>.</param>
/// <param name="Message">Safe to show to the user.</param>
public sealed record FieldError(string Field, string Message);
