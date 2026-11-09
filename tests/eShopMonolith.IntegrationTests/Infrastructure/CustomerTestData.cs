using System.Net;

namespace eShopMonolith.IntegrationTests.Infrastructure;

/// <summary>A customer registered through the real registration page, and an HTTP client signed in as them.</summary>
internal sealed record TestCustomer(string Email, string Password, string DisplayName, HttpClient Client);

internal static class CustomerTestData
{
    /// <summary>Registers a new customer (unique e-mail, random password). Registration signs them in.</summary>
    public static async Task<TestCustomer> RegisterCustomerAsync(this EShopWebApplicationFactory factory, string? displayName = null)
    {
        var email = $"customer-{Guid.NewGuid():N}@test.local";
        var password = $"Aa1!{Guid.NewGuid():N}";
        displayName ??= CatalogTestData.Unique("Customer");

        var client = factory.CreateClientWithoutRedirects();
        var response = await client.SubmitFormAsync("/Account/Register", new Dictionary<string, string>
        {
            ["DisplayName"] = displayName,
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = password,
        });
        if (response.StatusCode != HttpStatusCode.Redirect)
            throw new InvalidOperationException($"Registration failed with status {response.StatusCode}.");

        return new TestCustomer(email, password, displayName, client);
    }

    /// <summary>Puts units of a product in the customer's basket (through the product page's form).</summary>
    public static Task<HttpResponseMessage> AddToBasketAsync(this TestCustomer customer, Guid productId, int quantity = 1) =>
        customer.Client.SubmitFormAsync($"/Products/Details/{productId}", "/Basket/Add", new Dictionary<string, string>
        {
            ["productId"] = productId.ToString(),
            ["quantity"] = quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });

    /// <summary>Posts the checkout form with a valid address. On success the response redirects to the new order.</summary>
    public static Task<HttpResponseMessage> CheckoutAsync(this TestCustomer customer) =>
        customer.Client.SubmitFormAsync("/Profile", "/Checkout", new Dictionary<string, string>
        {
            ["FullName"] = customer.DisplayName,
            ["Street"] = "Main street 1",
            ["City"] = "Skopje",
            ["PostalCode"] = "1000",
            ["Country"] = "North Macedonia",
            ["Phone"] = "+389 70 000 000",
        });

    /// <summary>Posts the review form for a product as the given customer.</summary>
    public static Task<HttpResponseMessage> WriteReviewAsync(
        this TestCustomer customer, Guid productId, int rating = 5, string text = "Very good.", string? title = null) =>
        customer.Client.SubmitFormAsync($"/Reviews/Create?productId={productId}", new Dictionary<string, string>
        {
            ["Rating"] = rating.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Title"] = title ?? "",
            ["Text"] = text,
        });
}
