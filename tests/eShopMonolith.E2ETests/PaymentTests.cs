using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

/// <summary>A customer goes to the payment provider's site and comes back.</summary>
[Collection(BrowserCollection.Name)]
public sealed class PaymentTests(ShopInBrowser shop)
{
    [Fact]
    public Task A_customer_turns_back_once_then_pays_at_the_bank() => shop.RunAsync(async page =>
    {
        var customer = await shop.App.RegisterCustomerAsync();
        await customer.AddToBasketAsync(await shop.App.CreateProductAsync(await shop.App.CreateCategoryAsync(), price: 30m, stock: 3));
        await page.SignInAsync(customer.Email, customer.Password);

        await page.GotoAsync("/Checkout");
        await page.GetByLabel("Street and number").FillAsync("Main 1");
        await page.GetByLabel("City").FillAsync("Skopje");
        await page.GetByLabel("Postal code").FillAsync("1000");
        await page.GetByLabel("Country").FillAsync("North Macedonia");
        await page.GetByLabel("Phone").FillAsync("+389 70 000 000");
        await page.GetByLabel("Pay online with Bank").CheckAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Place order" }).ClickAsync();

        // From checkout to the bank, and back without paying.
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Pay 30.00" })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Back to the shop" }).ClickAsync();
        await Expect(page.Locator(".order-status")).ToHaveTextAsync("Awaiting payment");

        // From the order page to the bank, and back with a payment. Still signed in.
        await page.GetByRole(AriaRole.Button, new() { Name = "Pay now" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Approve" }).ClickAsync();
        await Expect(page.GetByText("Your payment arrived")).ToBeVisibleAsync();
        await Expect(page.Locator(".order-status")).ToHaveTextAsync("Placed");
        await Expect(page.GetByText("Paid with Bank")).ToBeVisibleAsync();
    });
}
