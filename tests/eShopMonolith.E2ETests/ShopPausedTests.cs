using System.Globalization;
using System.Text.RegularExpressions;
using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

/// <summary>The free database is used up until the next month: the page, and the two scripts that show the reason themselves.</summary>
[Collection(BrowserCollection.Name)]
public sealed class ShopPausedTests(ShopInBrowser shop)
{
    // Chromium reports every answer of 500 or more; here it is the point of the test.
    private const string Unavailable = "status of 503";

    private static readonly KeyValuePair<string, string> UsedUp =
        new(DatabaseRefusal.Header, DatabaseRefusal.FreeAmountUsedUp.ToString(CultureInfo.InvariantCulture));

    private static async Task PauseAsync(IPage page, string url) =>
        await page.RouteAsync(url, route => route.ContinueAsync(new() { Headers = route.Request.Headers.Append(UsedUp) }));

    [Fact]
    public Task A_customer_reads_when_the_shop_is_back() => shop.RunAsync(async page =>
    {
        var customer = await shop.App.RegisterCustomerAsync();
        await page.SignInAsync(customer.Email, customer.Password);
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Log out" })).ToBeVisibleAsync();
        await PauseAsync(page, "**/Orders");

        await page.GotoAsync("/Orders");

        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync(new Regex("^We('ll be back (on 1 \\w+|tomorrow)|'re opening again)$"));
        await Expect(page.GetByText("The shop is taking a break.")).ToBeVisibleAsync();
        await Expect(page.GetByText("the shop opens again by itself")).ToBeVisibleAsync();
    }, expectedProblem: Unavailable);

    [Fact]
    public Task A_payment_by_card_says_why_it_stopped() => shop.RunAsync(async page =>
    {
        await page.CheckoutByCardAsync(shop);
        var message = page.GetByRole(AriaRole.Alert);

        // Before the bank was asked.
        await PauseAsync(page, "**/Payments/StartCard/**");
        await page.PayByCardAsync(CardFieldsSdk.GoodCard);
        await Expect(message).ToContainTextAsync("The shop is taking a break");
        await Expect(message).ToContainTextAsync("Nothing was charged.");

        // After the bank said yes: the page cannot know whether the money was taken.
        await page.UnrouteAsync("**/Payments/StartCard/**");
        await PauseAsync(page, "**/Payments/ConfirmCard/**");
        await page.PayByCardAsync(CardFieldsSdk.GoodCard);
        await Expect(message).ToContainTextAsync("Open your order then to see whether the payment worked.");
        await Expect(message).Not.ToContainTextAsync("Nothing was charged");
    }, expectedProblem: Unavailable);

    [Fact]
    public Task The_assistant_says_why_it_does_not_answer() => shop.RunAsync(async page =>
    {
        var customer = await shop.App.RegisterCustomerAsync();
        await page.SignInAsync(customer.Email, customer.Password);
        await PauseAsync(page, "**/assistant/messages");
        await page.GetByRole(AriaRole.Button, new() { Name = "Ask the assistant" }).ClickAsync();

        var panel = page.Locator("#assistant");
        await panel.GetByLabel("Your message").FillAsync("A gift");
        await panel.GetByRole(AriaRole.Button, new() { Name = "Send" }).ClickAsync();

        await Expect(panel.GetByText("The shop is taking a break")).ToBeVisibleAsync();
    }, expectedProblem: Unavailable);
}
