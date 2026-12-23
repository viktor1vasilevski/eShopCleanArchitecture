using System.Text.RegularExpressions;
using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

[Collection(BrowserCollection.Name)]
public sealed class LayoutTests(ShopInBrowser shop)
{
    // A phone held upright: narrower than Bootstrap's md (shop) and lg (admin) breakpoints.
    private static readonly ViewportSize Phone = new() { Width = 390, Height = 844 };

    /// <summary>Bootstrap sets it when the menu stands still. A click while it still moves can miss the link.</summary>
    private static readonly Regex Open = new(@"\bshow\b");

    [Fact]
    public Task The_menus_open_on_a_phone() => shop.RunAsync(async page =>
    {
        // The shop: Bootstrap's collapse. Closed at first, so the burger is the only way to the links.
        await page.GotoAsync("/");
        var logIn = page.GetByRole(AriaRole.Link, new() { Name = "Log in" });
        await Expect(logIn).ToBeHiddenAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Toggle navigation" }).ClickAsync();
        await Expect(page.Locator("#mainNav")).ToHaveClassAsync(Open);
        await logIn.ClickAsync();
        await Expect(page).ToHaveURLAsync(new Uri(new Uri(shop.BaseUrl), "/Account/Login").ToString());

        // The admin area: Bootstrap's offcanvas sidebar.
        await page.SignInAsNewAdminAsync(shop);
        var products = page.Locator("#adminSidebar").GetByRole(AriaRole.Link, new() { Name = "Products" });
        await Expect(products).ToBeHiddenAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Open menu" }).ClickAsync();
        await Expect(page.Locator("#adminSidebar")).ToHaveClassAsync(Open);
        await products.ClickAsync();
        await Expect(page).ToHaveURLAsync(new Uri(new Uri(shop.BaseUrl), "/Admin/Products").ToString());
    }, Phone);
}
