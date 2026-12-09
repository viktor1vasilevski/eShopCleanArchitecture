using System.Text.RegularExpressions;
using static Microsoft.Playwright.Assertions;

namespace eShopMonolith.E2ETests;

[Collection(BrowserCollection.Name)]
public sealed partial class McpConsentTests(ShopInBrowser shop)
{
    [Fact]
    public Task Allow_on_the_consent_page_sends_the_browser_back_to_claude_with_a_code() => shop.RunAsync(async page =>
    {
        // Phase 24: the consent form posts to the shop, which redirects to Claude. Chrome checks that redirect against the
        // CSP's form-action and blocked it, while every HTTP test was green. Here the real browser follows it: the test
        // waits for the browser's request to Claude's callback – a blocked redirect never sends it. claude.ai does not
        // resolve in the test browser (ShopInBrowser), so the request goes nowhere.
        var (email, password, key) = await shop.App.CreateAdminAsync();
        await page.GotoAsync("/Account/Login");
        await page.GetByLabel("Email").FillAsync(email);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
        await page.GetByLabel("Code", new() { Exact = true }).FillAsync(Totp.Code(key!));
        await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Log out" })).ToBeVisibleAsync();

        // What Claude opens in the admin's browser: the authorization request with PKCE.
        await page.GotoAsync(McpOAuthFlow.AuthorizeUrl(McpOAuthFlow.Pkce.New().Challenge));
        await Expect(page.GetByRole(AriaRole.Heading, new() { NameRegex = ConnectRegex() })).ToBeVisibleAsync();

        var callback = await page.RunAndWaitForRequestAsync(
            () => page.GetByRole(AriaRole.Button, new() { Name = "Allow" }).ClickAsync(),
            CallbackRegex());

        Assert.Contains("state=state-123", callback.Url, StringComparison.Ordinal);
    });

    [GeneratedRegex("^Connect .+\\?$")]
    private static partial Regex ConnectRegex();

    // The registered redirect URI with the authorization code.
    [GeneratedRegex(@"^https://claude\.ai/api/mcp/auth_callback\?.*\bcode=[^&]+")]
    private static partial Regex CallbackRegex();
}
