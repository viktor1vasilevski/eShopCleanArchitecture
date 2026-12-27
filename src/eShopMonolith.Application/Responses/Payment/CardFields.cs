namespace eShopMonolith.Application.Responses.Payment;

/// <summary>What a page needs to show the provider's own fields for a card.</summary>
/// <param name="Script">The provider's script, on <c>PageOrigin</c>.</param>
/// <param name="ClientId">Which shop asks. Public: every visitor's browser gets it.</param>
public sealed record CardFields(Uri Script, string ClientId);