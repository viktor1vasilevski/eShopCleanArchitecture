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

    [Fact]
    public Task A_visitor_finds_a_product_by_describing_it() => shop.RunAsync(async page =>
    {
        // In a category of its own: the search box keeps the category, and other tests' products stay out.
        var categoryId = await shop.App.CreateCategoryAsync();
        var jacket = CatalogTestData.Unique("Wool jacket");
        var pan = CatalogTestData.Unique("Frying pan");
        await shop.App.CreateProductAsync(categoryId, jacket);
        await shop.App.CreateProductAsync(categoryId, pan);
        await shop.App.IndexProductSearchAsync();

        await page.GotoAsync($"/?categoryId={categoryId}");
        var search = page.GetByRole(AriaRole.Searchbox, new() { Name = "Search products" });
        await Expect(search).ToHaveAttributeAsync("placeholder", "Search by name or describe what you need");
        await search.FillAsync("something warm for winter");
        await page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();

        await Expect(page.GetByText(jacket)).ToBeVisibleAsync();
        await Expect(page.GetByText(pan)).ToHaveCountAsync(0);
    });

    [Fact]
    public Task A_customer_is_asked_before_cancelling_an_order() => shop.RunAsync(async page =>
    {
        // The order is made over HTTP: only the cancelling is under test.
        var customer = await shop.App.RegisterCustomerAsync();
        await customer.AddToBasketAsync(await shop.App.CreateProductAsync(await shop.App.CreateCategoryAsync(), stock: 3));
        var orderPath = (await customer.CheckoutAsync()).Headers.Location!.OriginalString;
        await page.SignInAsync(customer.Email, customer.Password);
        await page.GotoAsync(orderPath);

        // site.js: data-confirm asks first. The first answer is "Cancel" (no), the second "OK".
        var questions = new List<string>();
        var answers = new Queue<bool>([false, true]);
        var answered = new SemaphoreSlim(0);
        page.Dialog += (_, dialog) =>
        {
            questions.Add(dialog.Message);
            var answer = answers.Dequeue() ? dialog.AcceptAsync() : dialog.DismissAsync();
            _ = answer.ContinueWith(_ => answered.Release(), TaskScheduler.Default);
        };
        var cancelPosts = 0;
        page.Request += (_, request) =>
        {
            if (request.Method == "POST" && request.Url.Contains("/Orders/Cancel/", StringComparison.Ordinal))
                Interlocked.Increment(ref cancelPosts);
        };
        var cancel = page.GetByRole(AriaRole.Button, new() { Name = "Cancel order" });

        await cancel.ClickAsync();
        Assert.True(await answered.WaitAsync(TimeSpan.FromSeconds(10)), "No question was asked.");
        Assert.Equal(["Cancel this order?"], questions);
        Assert.Equal(0, cancelPosts);
        await Expect(page.Locator(".order-status")).ToHaveTextAsync("Placed");

        await cancel.ClickAsync();
        await Expect(page.GetByText("Your order was cancelled.")).ToBeVisibleAsync();
        await Expect(page.Locator(".order-status")).ToHaveTextAsync("Cancelled");
        Assert.Equal(2, questions.Count);
        Assert.Equal(1, cancelPosts);
    });

    [Fact]
    public Task The_browser_checks_a_form_before_it_is_sent() => shop.RunAsync(async page =>
    {
        var posts = 0;
        page.Request += (_, request) =>
        {
            if (request.Method == "POST")
                Interlocked.Increment(ref posts);
        };
        var password = $"Aa1!{Guid.NewGuid():N}";

        // jQuery Validation: the messages come from the view model's data annotations, without a round trip. Sent with
        // Enter: leaving a field shows its message at once, which moves the button down, so a click right after can miss it.
        await page.GotoAsync("/Account/Register");
        await page.GetByLabel("Email").FillAsync($"checked-{Guid.NewGuid():N}@test.local");
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
        await page.GetByLabel("Confirm password").FillAsync($"{password}x");
        await page.GetByLabel("Confirm password").PressAsync("Enter");

        await Expect(page.GetByText("Display name is required.")).ToBeVisibleAsync();
        await Expect(page.GetByText("The passwords do not match.")).ToBeVisibleAsync();
        Assert.Equal(0, posts);

        // Corrected, the form is sent, and registration signs the new customer in.
        await page.GetByLabel("Display name").FillAsync("Ana");
        await page.GetByLabel("Confirm password").FillAsync(password);
        await page.GetByLabel("Confirm password").PressAsync("Enter");
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Log out" })).ToBeVisibleAsync();
        Assert.Equal(1, posts);
    });

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"^Order \d{4}-\d{6}$")]
    private static partial Regex OrderNumberRegex();
}
