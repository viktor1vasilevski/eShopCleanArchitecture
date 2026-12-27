using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

/// <summary>A customer pays by card, in fields of another site. Only a browser sees a mistake in the CSP of that page.</summary>
[Collection(BrowserCollection.Name)]
public sealed class CardPaymentTests(ShopInBrowser shop)
{
    private async Task CheckoutByCardAsync(IPage page)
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

    private static ILocator PayButton(IPage page) => page.GetByRole(AriaRole.Button, new() { Name = "Pay $30.00" });

    private static async Task PayAsync(IPage page, string number)
    {
        await page.FrameLocator("iframe[title='number field']").GetByLabel("number").FillAsync(number);
        await PayButton(page).ClickAsync();
    }

    [Fact]
    public Task A_customer_tries_until_a_card_works() => shop.RunAsync(async page =>
    {
        await CheckoutByCardAsync(page);
        var message = page.GetByRole(AriaRole.Alert);

        await PayAsync(page, CardFieldsSdk.MistypedCard);
        await Expect(message).ToHaveTextAsync("Check the card number.");

        await PayAsync(page, CardFieldsSdk.UnconfirmedCard);
        await Expect(message).ToContainTextAsync("The card was not confirmed");

        await PayAsync(page, CardFieldsSdk.DeclinedCard);
        await Expect(message).ToContainTextAsync("Your bank declined the card");

        // The same page, without loading it again.
        await PayAsync(page, CardFieldsSdk.GoodCard);
        await Expect(page.GetByText("Your payment arrived")).ToBeVisibleAsync();
        await Expect(page.Locator(".order-status")).ToHaveTextAsync("Placed");
        await Expect(page.GetByText("Paid by card (Bank)")).ToBeVisibleAsync();
    });

    [Fact]
    public Task Without_the_banks_script_the_page_says_so_and_leads_to_the_order() => shop.RunAsync(async page =>
    {
        await page.RouteAsync("**/sdk.js", route => route.FulfillAsync(new() { ContentType = "text/javascript", Body = "" }));
        await CheckoutByCardAsync(page);

        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("The card fields could not be loaded");
        await Expect(PayButton(page)).ToBeDisabledAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Back to the order" }).ClickAsync();
        await Expect(page.Locator(".order-status")).ToHaveTextAsync("Awaiting payment");
        await page.GetByRole(AriaRole.Link, new() { Name = "Pay by card" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Pay by card" })).ToBeVisibleAsync();
    });

    [Fact]
    public Task A_customer_who_signed_out_in_another_tab_is_asked_to_log_in() => shop.RunAsync(async page =>
    {
        await CheckoutByCardAsync(page);
        await page.FrameLocator("iframe[title='number field']").GetByLabel("number").FillAsync(CardFieldsSdk.GoodCard);
        await page.Context.ClearCookiesAsync(new() { NameRegex = new("Identity|Auth") });

        await PayButton(page).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("Please log in again");
    });
}