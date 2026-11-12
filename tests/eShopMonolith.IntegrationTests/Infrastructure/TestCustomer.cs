namespace eShopMonolith.IntegrationTests.Infrastructure;

/// <summary>A customer registered through the real registration page, and an HTTP client signed in as them.</summary>
internal sealed record TestCustomer(string Email, string Password, string DisplayName, HttpClient Client);
