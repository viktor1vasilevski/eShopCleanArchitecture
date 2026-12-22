using eShopMonolith.Application.Responses.Assistant;
using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

/// <summary>The side panel with <see cref="FakeAssistantModel"/>: assistant.js, the cards and the tab's conversation.</summary>
[Collection(BrowserCollection.Name)]
public sealed class AssistantTests(ShopInBrowser shop)
{
    [Fact]
    public Task A_customer_asks_follows_a_card_and_keeps_the_conversation_until_signing_out() => shop.RunAsync(async page =>
    {
        var productName = CatalogTestData.Unique("Ohrid pearl necklace");
        var productId = await shop.App.CreateProductAsync(await shop.App.CreateCategoryAsync(), productName, price: 85m);
        var markup = CatalogTestData.Unique("markup");
        shop.App.Assistant.Script(markup, (_, _) => Task.FromResult(
            new AssistantModelReply("<img src=x data-injected> Try <b>this</b>", [], 100, 10)));
        var customer = await shop.App.RegisterCustomerAsync();
        await page.SignInAsync(customer.Email, customer.Password);

        var panel = page.Locator("#assistant");
        var message = panel.GetByLabel("Your message");
        await page.GetByRole(AriaRole.Button, new() { Name = "Ask the assistant" }).ClickAsync();
        await message.FillAsync(productName);
        await message.PressAsync("Enter");

        var card = panel.GetByRole(AriaRole.Link, new() { Name = productName });
        await Expect(card).ToBeVisibleAsync();
        await Expect(panel.GetByText(FakeAssistantModel.DefaultText)).ToBeVisibleAsync();

        // The model's text is shown as text: the markup is visible, nothing is built from it.
        await message.FillAsync(markup);
        await panel.GetByRole(AriaRole.Button, new() { Name = "Send" }).ClickAsync();
        await Expect(panel.GetByText("<b>this</b>")).ToBeVisibleAsync();
        await Expect(panel.Locator("[data-injected]")).ToHaveCountAsync(0);

        await card.ClickAsync();
        await Expect(page).ToHaveURLAsync(new Uri(new Uri(shop.BaseUrl), $"/Products/Details/{productId}").ToString());

        // Another page, the same conversation (this tab's sessionStorage).
        await page.GetByRole(AriaRole.Button, new() { Name = "Ask the assistant" }).ClickAsync();
        await Expect(panel.GetByRole(AriaRole.Link, new() { Name = productName })).ToBeVisibleAsync();
        await panel.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();

        // Signed out and in again: the conversation is gone.
        await page.GetByRole(AriaRole.Button, new() { Name = "Log out" }).ClickAsync();
        await page.SignInAsync(customer.Email, customer.Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Ask the assistant" }).ClickAsync();
        await Expect(panel.GetByRole(AriaRole.Link, new() { Name = productName })).ToHaveCountAsync(0);
    });

    [Fact]
    public Task The_conversation_goes_on_after_an_answer_longer_than_the_history_allows() => shop.RunAsync(async page =>
    {
        var question = CatalogTestData.Unique("long answer");
        // The emoji sits across the 2,000th character: half of it is not valid text.
        var longAnswer = new string('a', 1_999) + "😀 and more";
        shop.App.Assistant.Script(question, (_, _) => Task.FromResult(new AssistantModelReply(longAnswer, [], 100, 10)));
        var customer = await shop.App.RegisterCustomerAsync();
        await page.SignInAsync(customer.Email, customer.Password);

        var panel = page.Locator("#assistant");
        var message = panel.GetByLabel("Your message");
        await page.GetByRole(AriaRole.Button, new() { Name = "Ask the assistant" }).ClickAsync();
        await message.FillAsync(question);
        await message.PressAsync("Enter");
        await Expect(panel.GetByText("and more")).ToBeVisibleAsync();

        await message.FillAsync(CatalogTestData.Unique("next"));
        await message.PressAsync("Enter");

        await Expect(panel.GetByText(FakeAssistantModel.DefaultText)).ToBeVisibleAsync();
    });
}
