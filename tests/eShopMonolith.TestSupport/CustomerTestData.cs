using System.Net;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.TestSupport;

public static class CustomerTestData
{
    /// <summary>
    /// Registers a new customer (unique e-mail, random password). Registration signs them in. The address is confirmed
    /// directly in Identity unless <paramref name="confirmEmail"/> is <c>false</c> – most tests are not about the
    /// confirmation e-mail, but they all need it before a checkout (<c>AccountEmailTests</c> tests the real link).
    /// </summary>
    public static async Task<TestCustomer> RegisterCustomerAsync(
        this EShopWebApplicationFactory factory, string? displayName = null, bool confirmEmail = true)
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

        if (confirmEmail)
        {
            await factory.WithServiceAsync<UserManager<AppUser>, bool>(async users =>
            {
                var user = await users.FindByEmailAsync(email) ?? throw new InvalidOperationException("The new customer was not found.");
                var token = await users.GenerateEmailConfirmationTokenAsync(user);
                return (await users.ConfirmEmailAsync(user, token)).Succeeded
                    ? true
                    : throw new InvalidOperationException("Confirming the new customer's e-mail failed.");
            });
        }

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
    public static Task<HttpResponseMessage> CheckoutAsync(
        this TestCustomer customer, PaymentMethod paymentMethod = PaymentMethod.OnDelivery, bool byCard = false) =>
        customer.Client.SubmitFormAsync("/Profile", byCard ? "/Checkout?PaymentChannel=Card" : "/Checkout", new Dictionary<string, string>
        {
            ["FullName"] = customer.DisplayName,
            ["Street"] = "Main street 1",
            ["City"] = "Skopje",
            ["PostalCode"] = "1000",
            ["Country"] = "North Macedonia",
            ["Phone"] = "+389 70 000 000",
            ["PaymentMethod"] = paymentMethod.ToString(),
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
