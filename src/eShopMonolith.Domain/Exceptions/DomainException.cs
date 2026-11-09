namespace eShopMonolith.Domain.Exceptions;

/// <summary>
/// Thrown when an operation would break a domain rule (e.g. a negative price).
/// Input is validated before it reaches the domain, so in practice this is a last line of defence.
/// Application services turn it into a failed <c>Result</c> with the same code and message.
/// </summary>
/// <param name="code">Stable, machine-readable identifier, e.g. <c>Product.InsufficientStock</c>.</param>
/// <param name="message">Human-readable description, safe to show to the user.</param>
public class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
