namespace eShopMonolith.Domain.Exceptions;

/// <summary>
/// A broken domain rule. Input is validated earlier, so this is the last line of defence; services turn it into a
/// failed <c>Result</c> with the same code and message.
/// </summary>
/// <param name="code">Stable, machine-readable identifier, e.g. <c>Stock.Insufficient</c>.</param>
/// <param name="message">Human-readable description, safe to show to the user.</param>
public class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
