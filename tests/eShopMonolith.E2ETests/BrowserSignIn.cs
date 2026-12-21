using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

/// <summary>Signing in through the login form, the way a user does.</summary>
internal static class BrowserSignIn
{
    /// <summary>Email and password only; an admin then gets the code page.</summary>
    public static async Task SignInAsync(this IPage page, string email, string password)
    {
        await page.GotoAsync("/Account/Login");
        await page.GetByLabel("Email").FillAsync(email);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
    }

    /// <summary>
    /// A new admin of its own (an authenticator code is accepted only once), signed in with a code. Ends in the admin
    /// area.
    /// </summary>
    public static async Task SignInAsNewAdminAsync(this IPage page, ShopInBrowser shop)
    {
        var (email, password, key) = await shop.App.CreateAdminAsync();
        await page.SignInAsync(email, password);
        await page.GetByLabel("Code", new() { Exact = true }).FillAsync(Totp.Code(key!));
        await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Uri(new Uri(shop.BaseUrl), "/Admin").ToString());
    }
}
