using System.Globalization;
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

        await SignInAsync(page, email, password);
        await page.GetByLabel("Code", new() { Exact = true }).FillAsync(Totp.Code(key!));
        await page.GetByLabel("Don't ask for a code on this device for 30 days").CheckAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Uri(new Uri(shop.BaseUrl), "/Admin").ToString());

        await page.GetByRole(AriaRole.Button, new() { Name = "Log out" }).ClickAsync();
        await SignInAsync(page, email, password);

        // Remembered: straight to the admin area, no code page.
        await Expect(page).ToHaveURLAsync(new Uri(new Uri(shop.BaseUrl), "/Admin").ToString());
    });

    [Fact]
    public Task The_admin_uploads_a_product_image_and_creates_a_discount_with_the_forms_scripts() => shop.RunAsync(async page =>
    {
        var categoryName = CatalogTestData.Unique("Lamps");
        var categoryId = await shop.App.CreateCategoryAsync(categoryName);
        var productName = CatalogTestData.Unique("Floor lamp");
        var productId = await shop.App.CreateProductAsync(categoryId, productName);
        await SignInWithCodeAsync(page);

        // product-image.js: the chosen file is shown at once from a blob: URL (the CSP allows img-src blob:), then saved.
        await page.GotoAsync($"/Admin/Products/Edit/{productId}");
        await page.GetByLabel("Upload an image").SetInputFilesAsync(
            new FilePayload { Name = "lamp.png", MimeType = "image/png", Buffer = OnePixelPng });
        await Expect(page.GetByText("Preview – click Upload to save it.")).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Img, new() { Name = productName })).ToHaveAttributeAsync("src", new System.Text.RegularExpressions.Regex("^blob:"));
        await page.GetByRole(AriaRole.Button, new() { Name = "Upload", Exact = true }).ClickAsync();
        await Expect(page.GetByLabel("Replace the image")).ToBeVisibleAsync();
        var saved = page.GetByRole(AriaRole.Img, new() { Name = productName });
        await Expect(saved).Not.ToHaveAttributeAsync("src", new System.Text.RegularExpressions.Regex("^blob:"));
        // The browser really loaded it from blob storage (naturalWidth is 0 for a broken image).
        Assert.Equal(1, await saved.EvaluateAsync<int>("img => img.naturalWidth"));

        // discount-form.js: only the picker of the chosen scope is shown, and the help text of the chosen type.
        var discountName = CatalogTestData.Unique("Winter sale");
        await page.GotoAsync("/Admin/Discounts/Create");
        await page.GetByLabel("Name").FillAsync(discountName);
        await page.GetByLabel("Type").SelectOptionAsync(new SelectOptionValue { Label = "Fixed amount per unit" });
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

    private async Task SignInWithCodeAsync(IPage page)
    {
        var (email, password, key) = await shop.App.CreateAdminAsync();
        await SignInAsync(page, email, password);
        await page.GetByLabel("Code", new() { Exact = true }).FillAsync(Totp.Code(key!));
        await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Uri(new Uri(shop.BaseUrl), "/Admin").ToString());
    }

    private static async Task SignInAsync(IPage page, string email, string password)
    {
        await page.GotoAsync("/Account/Login");
        await page.GetByLabel("Email").FillAsync(email);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
    }
}
