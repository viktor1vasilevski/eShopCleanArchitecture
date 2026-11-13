using System.Net;
using eShopMonolith.IntegrationTests.Infrastructure;

namespace eShopMonolith.IntegrationTests;

/// <summary>Uses its own admin, so the seeded admin's password (used by other tests) never changes.</summary>
[Collection(WebAppCollection.Name)]
public sealed class ChangePasswordTests(EShopWebApplicationFactory factory)
{
    /// <summary>An admin of its own, with two-factor sign-in (the admin area needs it).</summary>
    private async Task<(string Email, string Password, string Key)> CreateAdminAsync()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        return (email, password, key!);
    }

    [Fact]
    public async Task After_a_change_only_the_new_password_works()
    {
        var (email, oldPassword, key) = await CreateAdminAsync();
        var newPassword = $"Bb2@{Guid.NewGuid():N}";
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginWithCodeAsync(email, oldPassword, key);

        var change = await client.SubmitFormAsync("/Admin/Account/ChangePassword", new Dictionary<string, string>
        {
            ["CurrentPassword"] = oldPassword,
            ["NewPassword"] = newPassword,
            ["ConfirmNewPassword"] = newPassword,
        });

        Assert.Equal(HttpStatusCode.Redirect, change.StatusCode);
        // Still signed in in this browser.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/Account/ChangePassword")).StatusCode);

        using var fresh = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.OK, (await fresh.LoginAsync(email, oldPassword)).StatusCode); // form again = failed
        Assert.Equal(HttpStatusCode.Redirect, (await fresh.LoginAsync(email, newPassword)).StatusCode);
    }

    [Fact]
    public async Task Wrong_current_password_is_reported()
    {
        var (email, password, key) = await CreateAdminAsync();
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginWithCodeAsync(email, password, key);
        var newPassword = $"Bb2@{Guid.NewGuid():N}";

        var change = await client.SubmitFormAsync("/Admin/Account/ChangePassword", new Dictionary<string, string>
        {
            ["CurrentPassword"] = "Wrong-password-1!",
            ["NewPassword"] = newPassword,
            ["ConfirmNewPassword"] = newPassword,
        });

        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
        Assert.Contains("The current password is incorrect.", await change.Content.ReadAsStringAsync());
    }
}
