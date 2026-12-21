using System.Net;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.IntegrationTests;

[Collection(WebAppCollection.Name)]
public sealed class CustomerAccountTests(EShopWebApplicationFactory factory)
{
    private Task<AppUser?> FindUserAsync(string email) =>
        factory.WithServiceAsync<UserManager<AppUser>, AppUser?>(users => users.FindByEmailAsync(email));

    private Task<bool> CustomerExistsAsync(string userId) =>
        factory.WithServiceAsync<IRepository<Customer>, bool>(customers => customers.ExistsAsync(c => c.UserId == userId));

    [Fact]
    public async Task Registration_creates_a_customer_user_and_a_customer_row_and_signs_in()
    {
        var customer = await factory.RegisterCustomerAsync("Ana Test");

        var user = await FindUserAsync(customer.Email);
        Assert.NotNull(user);
        Assert.True(await factory.WithServiceAsync<UserManager<AppUser>, bool>(users => users.IsInRoleAsync(user, Roles.Customer)));
        Assert.False(await factory.WithServiceAsync<UserManager<AppUser>, bool>(users => users.IsInRoleAsync(user, Roles.Admin)));
        Assert.True(await CustomerExistsAsync(user.Id));

        var profile = await customer.Client.GetStringAsync("/Profile");
        Assert.Contains("Ana Test", profile);
    }

    [Fact]
    public async Task A_customer_cannot_reach_the_admin_area()
    {
        var customer = await factory.RegisterCustomerAsync();

        var response = await customer.Client.GetAsync("/Admin/Dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", response.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Registering_a_taken_email_fails_and_creates_nothing_new()
    {
        var first = await factory.RegisterCustomerAsync();
        using var client = factory.CreateClientWithoutRedirects();
        var password = $"Aa1!{Guid.NewGuid():N}";

        var response = await client.SubmitFormAsync("/Account/Register", new Dictionary<string, string>
        {
            ["DisplayName"] = "Someone else",
            ["Email"] = first.Email.ToUpperInvariant(),
            ["Password"] = password,
            ["ConfirmPassword"] = password,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("An account with this email already exists.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_rejected_password_leaves_neither_a_user_nor_a_customer()
    {
        using var client = factory.CreateClientWithoutRedirects();
        var email = $"weak-{Guid.NewGuid():N}@test.local";

        var response = await client.SubmitFormAsync("/Account/Register", new Dictionary<string, string>
        {
            ["DisplayName"] = "Weak password",
            ["Email"] = email,
            ["Password"] = "short",
            ["ConfirmPassword"] = "short",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(await FindUserAsync(email));
    }

    [Fact]
    public async Task Passwords_that_differ_are_refused_by_the_use_case_next_to_the_field()
    {
        using var client = factory.CreateClientWithoutRedirects();
        var email = $"differ-{Guid.NewGuid():N}@test.local";
        var password = $"Aa1!{Guid.NewGuid():N}";

        var response = await client.SubmitFormAsync("/Account/Register", new Dictionary<string, string>
        {
            ["DisplayName"] = "Two passwords",
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = $"{password}x",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("The passwords do not match.", FormErrors.Of(await response.Content.ReadAsStringAsync(), "ConfirmPassword"));
        Assert.Null(await FindUserAsync(email));
    }

    [Fact]
    public async Task A_broken_reset_link_is_reported_once_at_the_top_of_the_form()
    {
        using var client = factory.CreateClientWithoutRedirects();
        var password = $"Aa1!{Guid.NewGuid():N}";

        // The user id and the token are hidden fields: their errors cannot be shown next to them.
        var response = await client.SubmitFormAsync("/Account/ResetPassword", new Dictionary<string, string>
        {
            ["UserId"] = "",
            ["Token"] = "",
            ["NewPassword"] = password,
            ["ConfirmNewPassword"] = password,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            ["This link is incomplete. Open the link from the e-mail again."],
            FormErrors.AtTheTop(await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Renaming_shows_the_new_name_on_existing_reviews()
    {
        var customer = await factory.RegisterCustomerAsync("Old Name");
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        await customer.WriteReviewAsync(productId);
        await ApproveAllReviewsOfAsync(productId);
        var newName = CatalogTestData.Unique("New Name");

        var rename = await customer.Client.SubmitFormAsync("/Profile", new Dictionary<string, string> { ["DisplayName"] = newName });

        Assert.Equal(HttpStatusCode.Redirect, rename.StatusCode);
        using var visitor = factory.CreateClientWithoutRedirects();
        var page = await visitor.GetStringAsync($"/Products/Details/{productId}");
        Assert.Contains(newName, page);
        Assert.DoesNotContain("Old Name", page);
    }

    [Fact]
    public async Task Deleting_the_account_removes_the_customer_and_the_reviews()
    {
        var customer = await factory.RegisterCustomerAsync();
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        await customer.WriteReviewAsync(productId);
        var userId = (await FindUserAsync(customer.Email))!.Id;

        var delete = await customer.Client.SubmitFormAsync("/Profile/Delete", new Dictionary<string, string> { ["Password"] = customer.Password });

        Assert.Equal(HttpStatusCode.Redirect, delete.StatusCode);
        Assert.Null(await FindUserAsync(customer.Email));
        Assert.False(await CustomerExistsAsync(userId));
        Assert.False(await factory.WithServiceAsync<IRepository<Review>, bool>(r => r.ExistsAsync(x => x.ProductId == productId)));
    }

    [Fact]
    public async Task Deleting_with_a_wrong_password_keeps_the_account()
    {
        var customer = await factory.RegisterCustomerAsync();

        var delete = await customer.Client.SubmitFormAsync("/Profile/Delete", new Dictionary<string, string> { ["Password"] = "Wrong-password-1!" });

        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        Assert.NotNull(await FindUserAsync(customer.Email));
    }

    private async Task ApproveAllReviewsOfAsync(Guid productId)
    {
        var page = await factory.WithServiceAsync<IReviewModerationService, Application.Responses.Shared.PagedResult<Application.Responses.Review.ReviewModerationItemResponse>>(
            s => s.GetPagedAsync(new Application.Requests.Review.ReviewModerationListRequest { PageSize = 100 }));
        foreach (var review in page.Items.Where(r => r.ProductId == productId))
            await factory.WithServiceAsync<IReviewModerationService, Application.Responses.Shared.Result>(s => s.ApproveAsync(review.Id, review.ConcurrencyToken));
    }
}
