using System.Net;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.IntegrationTests;

/// <summary>Uses its own admin, so the seeded admin's password (used by other tests) never changes.</summary>
[Collection(WebAppCollection.Name)]
public sealed class ChangePasswordTests(EShopWebApplicationFactory factory)
{
    private async Task<(string Email, string Password)> CreateAdminAsync()
    {
        var email = $"admin-{Guid.NewGuid():N}@test.local";
        var password = $"Aa1!{Guid.NewGuid():N}";
        await factory.WithServiceAsync<UserManager<AppUser>, bool>(async users =>
        {
            var user = new AppUser { UserName = email, Email = email, RegisteredAtUtc = DateTime.UtcNow };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, Roles.Admin)).Succeeded);
            return true;
        });
        return (email, password);
    }

    [Fact]
    public async Task After_a_change_only_the_new_password_works()
    {
        var (email, oldPassword) = await CreateAdminAsync();
        var newPassword = $"Bb2@{Guid.NewGuid():N}";
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginAsync(email, oldPassword);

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
        var (email, password) = await CreateAdminAsync();
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginAsync(email, password);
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
