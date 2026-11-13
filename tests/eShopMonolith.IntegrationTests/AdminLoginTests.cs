using System.Net;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.Infrastructure.Seed;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

[Collection(WebAppCollection.Name)]
public sealed class AdminLoginTests(EShopWebApplicationFactory factory)
{
    [Fact]
    public async Task Anonymous_request_to_admin_dashboard_redirects_to_login()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var response = await client.GetAsync("/Admin/Dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Seeded_admin_can_log_in_and_reach_dashboard()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var password = await client.LoginAsync(factory.AdminEmail, factory.AdminPassword);
        // The admin has two-factor sign-in: the password alone leads to the code page, not into the admin area.
        Assert.StartsWith("/Account/LoginWithCode", password.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Admin/Dashboard")).StatusCode);

        var login = await client.SubmitFormAsync(password.Headers.Location.OriginalString, "/Account/LoginWithCode",
            new Dictionary<string, string> { ["Code"] = Totp.Code(factory.AdminAuthenticatorKey) });

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        // The area route defaults to the dashboard, so the generated link is the short "/Admin".
        Assert.Equal("/Admin", login.Headers.Location!.OriginalString);

        var dashboard = await client.GetAsync("/Admin/Dashboard");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        Assert.Contains($"Hello, {factory.AdminEmail}", await dashboard.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Admin_can_log_out()
    {
        using var client = await factory.CreateAdminClientAsync();

        var logout = await client.SubmitFormAsync("/Admin/Dashboard", "/Account/Logout", new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        var dashboard = await client.GetAsync("/Admin/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, dashboard.StatusCode);
        Assert.StartsWith("/Account/Login", dashboard.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Wrong_password_fails()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var login = await client.LoginAsync(factory.AdminEmail, "Wrong-password-1!");

        Assert.Equal(HttpStatusCode.OK, login.StatusCode); // form re-rendered, no redirect
        Assert.Contains("Invalid email or password.", await login.Content.ReadAsStringAsync());

        var dashboard = await client.GetAsync("/Admin/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, dashboard.StatusCode);
    }

    [Fact]
    public async Task Empty_login_form_shows_validation_errors_instead_of_crashing()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var login = await client.LoginAsync(email: "", password: "");

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var html = await login.Content.ReadAsStringAsync();
        Assert.Contains("Email is required.", html);
        Assert.Contains("Password is required.", html);
    }

    [Fact]
    public async Task User_without_the_admin_role_is_denied_the_admin_area()
    {
        var email = $"customer-{Guid.NewGuid():N}@test.local";
        var password = $"Aa1!{Guid.NewGuid():N}";
        await CreateUserAsync(email, password, Roles.Customer);
        using var client = factory.CreateClientWithoutRedirects();

        var login = await client.LoginAsync(email, password);
        Assert.Equal("/", login.Headers.Location!.OriginalString); // a customer lands in the shop

        var dashboard = await client.GetAsync("/Admin/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, dashboard.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", dashboard.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Seeding_twice_does_not_create_a_second_admin()
    {
        // Other tests may add users to the shared database, so compare before/after.
        var adminsBefore = await GetAdminEmailsAsync();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<IdentitySeeder>();
            await seeder.SeedAsync();
            await seeder.SeedAsync();
        }

        var adminsAfter = await GetAdminEmailsAsync();

        Assert.Equal(adminsBefore.Order(), adminsAfter.Order());
        Assert.Single(adminsAfter, email => email == factory.AdminEmail);
    }

    private Task<bool> CreateUserAsync(string email, string password, string role) =>
        factory.WithServiceAsync<UserManager<AppUser>, bool>(async userManager =>
        {
            var user = new AppUser { UserName = email, Email = email, RegisteredAtUtc = DateTime.UtcNow };
            Assert.True((await userManager.CreateAsync(user, password)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
            return true;
        });

    private Task<List<string?>> GetAdminEmailsAsync() =>
        factory.WithServiceAsync<UserManager<AppUser>, List<string?>>(async userManager =>
            (await userManager.GetUsersInRoleAsync(Roles.Admin)).Select(a => a.Email).ToList());
}
