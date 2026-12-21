namespace eShopMonolith.Application.Responses.Shared;

/// <summary>Describes an expected failure (not an exception). Not sealed: see <see cref="ValidationError"/>.</summary>
/// <param name="Code">Stable, machine-readable identifier, e.g. <c>Account.InvalidCredentials</c>.</param>
/// <param name="Message">Human-readable description, safe to show to the user.</param>
public record Error(string Code, string Message)
{
    public static readonly Error None = new(string.Empty, string.Empty);
}
