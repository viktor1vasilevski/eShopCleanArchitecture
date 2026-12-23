using System.Globalization;
using System.Text.RegularExpressions;
using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

[Collection(BrowserCollection.Name)]
public sealed class AdminTests(ShopInBrowser shop)
{
    // A tiny valid PNG (1×1 pixel): the server checks an image by its content, not by its name.
    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [Fact]
    public Task The_admin_signs_in_with_a_code_and_a_remembered_browser_skips_it() => shop.RunAsync(async page =>
    {
        // An admin of its own: an authenticator code is accepted only once.
        var (email, password, key) = await shop.App.CreateAdminAsync();

        await page.SignInAsync(email, password);
        await page.GetByLabel("Code", new() { Exact = true }).FillAsync(Totp.Code(key!));
        await page.GetByLabel("Don't ask for a code on this device for 30 days").CheckAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Uri(new Uri(shop.BaseUrl), "/Admin").ToString());

        await page.GetByRole(AriaRole.Button, new() { Name = "Log out" }).ClickAsync();
        await page.SignInAsync(email, password);

        // Remembered: straight to the admin area, no code page.
        await Expect(page).ToHaveURLAsync(new Uri(new Uri(shop.BaseUrl), "/Admin").ToString());
    });

    [Fact]
    public Task The_admin_creates_a_product_with_an_image_and_a_discount_with_the_forms_scripts() => shop.RunAsync(async page =>
    {
        var categoryName = CatalogTestData.Unique("Lamps");
        await shop.App.CreateCategoryAsync(categoryName);
        var productName = CatalogTestData.Unique("Floor lamp");
        await page.SignInAsNewAdminAsync(shop);

        // product-image.js: the chosen file is sent at once and shown from the server, before Save.
        await page.GotoAsync("/Admin/Products/Create");
        await page.GetByLabel("Name").FillAsync(productName);
        await page.GetByLabel("Category").SelectOptionAsync(new SelectOptionValue { Label = categoryName });
        await page.GetByLabel("Price").FillAsync("9.999"); // only the server says no: the page comes back
        await page.GetByLabel("Image", new() { Exact = true }).SetInputFilesAsync(
            new FilePayload { Name = "lamp.png", MimeType = "image/png", Buffer = OnePixelPng });
        await Expect(page.GetByText("New image – it is kept when you save.")).ToBeVisibleAsync();
        var preview = page.GetByRole(AriaRole.Img, new() { Name = "Product image preview" });
        await Expect(preview).ToHaveAttributeAsync("src", new Regex("^/Admin/Products/StagedImage/"));
        await page.GetByRole(AriaRole.Button, new() { Name = "Create product" }).ClickAsync();

        // The form error does not lose the image.
        await Expect(page.GetByText("Price cannot have more than 2 decimal places.")).ToBeVisibleAsync();
        await Expect(preview).ToHaveAttributeAsync("src", new Regex("^/Admin/Products/StagedImage/"));
        await page.GetByLabel("Price").FillAsync("49.90");
        await page.GetByRole(AriaRole.Button, new() { Name = "Create product" }).ClickAsync();

        await Expect(page.GetByText($"Product \"{productName}\" was created.")).ToBeVisibleAsync();
        await page.GotoAsync($"/Admin/Products?search={Uri.EscapeDataString(productName)}");
        var saved = page.Locator("tr", new() { HasText = productName }).Locator("img.admin-thumb");
        await Expect(saved).ToHaveAttributeAsync("src", new Regex("^/images/products/"));
        // The browser really loaded it from blob storage (naturalWidth is 0 for a broken image).
        await Expect(saved).ToHaveJSPropertyAsync("naturalWidth", 1);

        // The visibility button sits inside the product form's layout but submits its own form.
        await page.GetByRole(AriaRole.Link, new() { Name = productName }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Hide from shop" }).ClickAsync();
        await Expect(page.GetByText("The product is now hidden from the shop.")).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Show in shop" })).ToBeVisibleAsync();

        // discount-form.js: only the picker of the chosen scope is shown, and the help text of the chosen type.
        var discountName = CatalogTestData.Unique("Winter sale");
        await page.GotoAsync("/Admin/Discounts/Create");
        await page.GetByLabel("Name").FillAsync(discountName);
        await page.GetByLabel("Type").SelectOptionAsync(new SelectOptionValue { Label = "Fixed amount per unit (USD)" });
        await Expect(page.GetByText("Taken off each unit.")).ToBeVisibleAsync();
        await Expect(page.GetByText("Whole number from 1 to")).ToBeHiddenAsync();
        await page.GetByLabel("Value").FillAsync("2");
        await page.GetByLabel("A whole category").CheckAsync();
        await Expect(page.GetByLabel("Product", new() { Exact = true })).ToBeHiddenAsync();
        await page.GetByLabel("Category", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Label = categoryName });
        await page.GetByLabel("Starts").FillAsync(DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture));
        await page.GetByRole(AriaRole.Button, new() { Name = "Create discount" }).ClickAsync();

        await Expect(page.GetByText($"Discount \"{discountName}\" was created.")).ToBeVisibleAsync();
    });

    [Fact]
    public Task The_dashboard_chart_shows_a_tooltip_on_hover() => shop.RunAsync(async page =>
    {
        await shop.App.CreateProductAsync(await shop.App.CreateCategoryAsync(CatalogTestData.Unique("Lamps")));
        await page.SignInAsNewAdminAsync(shop);

        // dashboard-charts.js: the text comes from the arc's data-tip. The first arc starts at 12 o'clock, so a point
        // just right of the top of the ring is on it (the ring's centre is a hole).
        var arc = page.Locator("section", new() { Has = page.GetByRole(AriaRole.Heading, new() { Name = "Stock of visible products" }) })
            .Locator(".admin-donut-arc").First;
        var box = (await arc.BoundingBoxAsync())!;
        await arc.HoverAsync(new() { Position = new() { X = box.Width / 2 + 4, Y = 2 }, Force = true });

        var tooltip = page.Locator(".admin-chart-tooltip");
        await Expect(tooltip).ToBeVisibleAsync();
        await Expect(tooltip).ToHaveTextAsync(new Regex(@"^[\w ()1–5-]+: \d+ \(\d+%\)$"));
    });

    [Fact]
    public Task A_second_click_does_not_add_the_stock_twice() => shop.RunAsync(async page =>
    {
        var name = CatalogTestData.Unique("Mug");
        await shop.App.CreateProductAsync(await shop.App.CreateCategoryAsync(), name, stock: 5);
        await page.SignInAsNewAdminAsync(shop);
        await page.GotoAsync($"/Admin/Products?search={Uri.EscapeDataString(name)}");
        await page.GetByRole(AriaRole.Link, new() { Name = "Add stock" }).ClickAsync();
        var quantity = page.GetByLabel("How many arrived?");
        var add = page.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true });

        // A form the browser refuses was not sent: the button must stay usable.
        await add.ClickAsync();
        await Expect(page.GetByText("Enter how many arrived.")).ToBeVisibleAsync();
        await Expect(add).ToBeEnabledAsync();

        // Key by key: the message goes away while typing, not under the click, which would move the button.
        await quantity.PressSequentiallyAsync("20");
        await Expect(page.GetByText("Enter how many arrived.")).ToBeHiddenAsync();

        // site.js: data-submit-once. "204 No Content" leaves the page open, as while a slow answer is on its way. (Two
        // clicks at full speed would prove nothing: the browser merges them.)
        const string addStock = "**/Admin/Products/AddStock/**";
        await page.RouteAsync(addStock, route => route.FulfillAsync(new() { Status = 204 }));
        await add.ClickAsync();
        await Expect(add).ToBeDisabledAsync();

        await page.UnrouteAsync(addStock);
        await page.ReloadAsync();
        await quantity.PressSequentiallyAsync("20");
        await add.ClickAsync();
        await Expect(page.GetByText($"Added 20 to \"{name}\". 25 in stock now.")).ToBeVisibleAsync();
    });
}
