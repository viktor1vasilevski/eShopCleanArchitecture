using System.Text.RegularExpressions;
using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

[Collection(BrowserCollection.Name)]
public sealed partial class CustomerTests(ShopInBrowser shop)
{
    [Fact]
    public Task A_new_customer_confirms_the_address_and_buys() => shop.RunAsync(async page =>
    {
        var productName = CatalogTestData.Unique("Desk lamp");
        var productId = await shop.App.CreateProductAsync(await shop.App.CreateCategoryAsync(), productName, price: 12.50m, stock: 5);
        var email = $"buyer-{Guid.NewGuid():N}@test.local";
        var password = $"Aa1!{Guid.NewGuid():N}";

        // Registration signs the new customer in.
        await page.GotoAsync("/Account/Register");
        await page.GetByLabel("Display name").FillAsync("Ana");
        await page.GetByLabel("Email").FillAsync(email);
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
        await page.GetByLabel("Confirm password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Create account" }).ClickAsync();

        // The confirmation e-mail comes through the outbox. Its link names Shop:PublicBaseUrl, not this run's port, so
        // the browser follows its path and query.
        var mail = await shop.App.Emails.WaitForAsync("Confirm your e-mail address", email);
        var link = new Uri(LinkRegex().Match(mail.Body).Value);
        await page.GotoAsync(link.PathAndQuery);
        await page.GetByRole(AriaRole.Button, new() { Name = "Confirm my address" }).ClickAsync();
        await Expect(page.GetByText("Your e-mail address is confirmed")).ToBeVisibleAsync();

        await page.GotoAsync($"/Products/Details/{productId}");
        await page.GetByLabel("Quantity").FillAsync("2");
        await page.GetByRole(AriaRole.Button, new() { Name = "Add to basket" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Your basket" })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Checkout", Exact = true }).ClickAsync();

        await page.GetByLabel("Full name").FillAsync("Ana Petrovska");
        await page.GetByLabel("Street and number").FillAsync("Main street 1");
        await page.GetByLabel("City").FillAsync("Skopje");
        await page.GetByLabel("Postal code").FillAsync("1000");
        await page.GetByLabel("Country").FillAsync("North Macedonia");
        await page.GetByLabel("Phone").FillAsync("+389 70 000 000");
        await page.GetByRole(AriaRole.Button, new() { Name = "Place order" }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Heading, new() { NameRegex = OrderNumberRegex() })).ToBeVisibleAsync();
        await Expect(page.GetByText("Your order has been placed")).ToBeVisibleAsync();
        await Expect(page.GetByText(productName).First).ToBeVisibleAsync();
    });

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"^Order \d{4}-\d{6}$")]
    private static partial Regex OrderNumberRegex();
}
