using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

/// <summary>A customer pays by card, in fields of another site. Only a browser sees a mistake in the CSP of that page.</summary>
[Collection(BrowserCollection.Name)]
public sealed class CardPaymentTests(ShopInBrowser shop)
{
    [Fact]
    public Task A_customer_tries_until_a_card_works() => shop.RunAsync(async page =>
    {
        await page.CheckoutByCardAsync(shop);
        var message = page.GetByRole(AriaRole.Alert);

        await page.PayByCardAsync(CardFieldsSdk.MistypedCard);
        await Expect(message).ToHaveTextAsync("Check the card number.");

        await page.PayByCardAsync(CardFieldsSdk.UnconfirmedCard);
        await Expect(message).ToContainTextAsync("The card was not confirmed");

        await page.PayByCardAsync(CardFieldsSdk.DeclinedCard);
        await Expect(message).ToContainTextAsync("Your bank declined the card");

        // The same page, without loading it again.
        await page.PayByCardAsync(CardFieldsSdk.GoodCard);
        await Expect(page.GetByText("Your payment arrived")).ToBeVisibleAsync();
        await Expect(page.Locator(".order-status")).ToHaveTextAsync("Placed");
        await Expect(page.GetByText("Paid by card (Bank)")).ToBeVisibleAsync();
    });

    [Fact]
    public Task Without_the_banks_script_the_page_says_so_and_leads_to_the_order() => shop.RunAsync(async page =>
    {
        await page.RouteAsync("**/sdk.js", route => route.FulfillAsync(new() { ContentType = "text/javascript", Body = "" }));
        await page.CheckoutByCardAsync(shop);

        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("The card fields could not be loaded");
        await Expect(page.CardPayButton()).ToBeDisabledAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Back to the order" }).ClickAsync();
        await Expect(page.Locator(".order-status")).ToHaveTextAsync("Awaiting payment");
        await page.GetByRole(AriaRole.Link, new() { Name = "Pay by card" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Pay by card" })).ToBeVisibleAsync();
    });

    [Fact]
    public Task A_customer_who_signed_out_in_another_tab_is_asked_to_log_in() => shop.RunAsync(async page =>
    {
        await page.CheckoutByCardAsync(shop);
        await page.FrameLocator("iframe[title='number field']").GetByLabel("number").FillAsync(CardFieldsSdk.GoodCard);
        await page.Context.ClearCookiesAsync(new() { NameRegex = new("Identity|Auth") });

        await page.CardPayButton().ClickAsync();

        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("Please log in again");
    });
}