using System.Net;
using eShopMonolith.IntegrationTests.Infrastructure;
using eShopMonolith.Web.Security;

namespace eShopMonolith.IntegrationTests;

/// <summary>Every kind of response carries the browser protections (SecurityHeaders).</summary>
[Collection(WebAppCollection.Name)]
public sealed class SecurityHeadersTests(EShopWebApplicationFactory factory)
{
    [Theory]
    [InlineData("/")]                                   // a shop page
    [InlineData("/css/site.css")]                       // a static file
    [InlineData("/does-not-exist")]                     // the 404 status page
    [InlineData("/__test/throw/unexpected/headers")]    // the error page after an exception
    [InlineData("/Admin")]                              // a redirect to the login page
    public async Task Every_response_carries_the_security_headers(string path)
    {
        using var client = factory.CreateClientWithoutRedirects();

        var response = await client.GetAsync(path);

        AssertSecurityHeaders(response);
    }

    [Fact]
    public async Task Admin_pages_carry_the_security_headers()
    {
        using var admin = await factory.CreateAdminClientAsync();

        var response = await admin.GetAsync("/Admin/Products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertSecurityHeaders(response);
    }

    [Fact]
    public void The_policy_allows_no_inline_code()
    {
        // 'unsafe-inline' (or 'unsafe-eval') would switch off the protection CSP is there for.
        Assert.DoesNotContain("unsafe-", SecurityHeaders.ContentSecurityPolicy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", SecurityHeaders.ContentSecurityPolicy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_server_does_not_name_itself()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var response = await client.GetAsync("/");

        Assert.False(response.Headers.Contains("Server"));
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, Single(response, "Content-Security-Policy"));
        Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
        Assert.Equal("strict-origin-when-cross-origin", Single(response, "Referrer-Policy"));
        Assert.Equal("DENY", Single(response, "X-Frame-Options"));
        Assert.Equal("same-origin", Single(response, "Cross-Origin-Opener-Policy"));
        Assert.Contains("camera=()", Single(response, "Permissions-Policy"), StringComparison.Ordinal);
    }

    private static string Single(HttpResponseMessage response, string name) =>
        Assert.Single(response.Headers.TryGetValues(name, out var values)
            ? values
            : response.Content.Headers.TryGetValues(name, out var contentValues) ? contentValues : []);
}
