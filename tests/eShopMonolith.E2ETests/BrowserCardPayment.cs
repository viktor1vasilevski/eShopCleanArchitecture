using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

/// <summary>Up to the card page and through it, the way a customer goes.</summary>
internal static class BrowserCardPayment
{
    /// <summary>A new customer orders for $30.00 and ends on the card page.</summary>
    public static async Task CheckoutByCardAsync(this IPage page, ShopInBrowser shop)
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
        await page.GetByRole(AriaRole.Button, new() { Name = "Pay by card" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Pay by card" })).ToBeVisibleAsync();
    }

    public static ILocator CardPayButton(this IPage page) => page.GetByRole(AriaRole.Button, new() { Name = "Pay $30.00" });

    public static async Task PayByCardAsync(this IPage page, string number)
    {
        await page.FrameLocator("iframe[title='number field']").GetByLabel("number").FillAsync(number);
        await page.CardPayButton().ClickAsync();
    }
}
