namespace eShopMonolith.Application.Responses.Account;

public sealed record LoginResponse(string Email, bool IsAdmin);
