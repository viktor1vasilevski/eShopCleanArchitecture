using System.Net;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

[Collection(WebAppCollection.Name)]
public sealed class ReviewTests(EShopWebApplicationFactory factory)
{
    private async Task<Guid> NewProductAsync(bool active = true) =>
        await factory.CreateProductAsync(await factory.CreateCategoryAsync(), active: active);

    private async Task<ReviewModerationItemResponse> FindForModerationAsync(Guid productId, string? authorName = null)
    {
        var page = await factory.WithServiceAsync<IReviewModerationService, PagedResult<ReviewModerationItemResponse>>(s =>
            s.GetPagedAsync(new ReviewModerationListRequest { Search = authorName, PageSize = 100 }));
        return page.Items.Single(r => r.ProductId == productId && (authorName is null || r.AuthorName == authorName));
    }

    private Task<CatalogProductDetailsResponse> GetProductAsync(Guid productId) =>
        factory.WithServiceAsync<ICatalogService, CatalogProductDetailsResponse>(async s => (await s.GetProductAsync(productId)).Value);

    private async Task ApproveAsync(Guid productId, string authorName)
    {
        var review = await FindForModerationAsync(productId, authorName);
        var result = await factory.WithServiceAsync<IReviewModerationService, Result>(s => s.ApproveAsync(review.Id, review.ConcurrencyToken));
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task A_review_is_public_only_after_the_admin_approves_it()
    {
        var productId = await NewProductAsync();
        var customer = await factory.RegisterCustomerAsync();
        using var visitor = factory.CreateClientWithoutRedirects();

        var write = await customer.WriteReviewAsync(productId, text: "Pending text that nobody sees yet");
        Assert.Equal(HttpStatusCode.Redirect, write.StatusCode);
        Assert.DoesNotContain("Pending text that nobody sees yet", await visitor.GetStringAsync($"/Products/Details/{productId}"));

        using var admin = await factory.CreateAdminClientAsync();
        var review = await FindForModerationAsync(productId);
        var approve = await admin.SubmitFormAsync("/Admin/Reviews", $"/Admin/Reviews/Approve/{review.Id}",
            new Dictionary<string, string> { ["concurrencyToken"] = review.ConcurrencyToken });
        Assert.Equal(HttpStatusCode.Redirect, approve.StatusCode);

        var page = await visitor.GetStringAsync($"/Products/Details/{productId}");
        Assert.Contains("Pending text that nobody sees yet", page);
        Assert.Contains(customer.DisplayName, page);
        Assert.DoesNotContain(customer.Email, page);
    }

    [Fact]
    public async Task The_average_counts_only_approved_reviews()
    {
        var productId = await NewProductAsync();
        var five = await factory.RegisterCustomerAsync();
        var three = await factory.RegisterCustomerAsync();
        var one = await factory.RegisterCustomerAsync();
        await five.WriteReviewAsync(productId, rating: 5);
        await three.WriteReviewAsync(productId, rating: 3);
        await one.WriteReviewAsync(productId, rating: 1); // stays pending

        await ApproveAsync(productId, five.DisplayName);
        await ApproveAsync(productId, three.DisplayName);

        var product = await GetProductAsync(productId);
        Assert.Equal(4.0, product.RatingAverage);
        Assert.Equal(2, product.RatingCount);
    }

    [Fact]
    public async Task A_product_without_approved_reviews_has_no_rating()
    {
        var product = await GetProductAsync(await NewProductAsync());

        Assert.Null(product.RatingAverage);
        Assert.Equal(0, product.RatingCount);
    }

    [Fact]
    public async Task A_customer_can_review_a_product_only_once()
    {
        var productId = await NewProductAsync();
        var customer = await factory.RegisterCustomerAsync();
        await customer.WriteReviewAsync(productId);

        // The form sends them to their existing review.
        var form = await customer.Client.GetAsync($"/Reviews/Create?productId={productId}");
        Assert.Equal(HttpStatusCode.Redirect, form.StatusCode);
        Assert.StartsWith("/Reviews/Edit/", form.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Unique_index_stops_a_second_review_that_skips_the_check()
    {
        var productId = await NewProductAsync();
        var customer = await factory.RegisterCustomerAsync();
        await customer.WriteReviewAsync(productId);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var product = await services.GetRequiredService<IRepository<Product>>().GetByIdAsync(productId);
        var author = await services.GetRequiredService<IRepository<Customer>>().FindAsync(c => c.DisplayName.Value == customer.DisplayName);
        services.GetRequiredService<IRepository<Review>>().Add(Review.Create(product!, author!, 2, null, "Again"));
        var saved = await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync();

        Assert.Equal(CommonErrors.Duplicate, saved.Error);
    }

    [Fact]
    public async Task A_hidden_product_cannot_be_reviewed()
    {
        var productId = await NewProductAsync(active: false);
        var customer = await factory.RegisterCustomerAsync();

        var form = await customer.Client.GetAsync($"/Reviews/Create?productId={productId}");

        Assert.Equal(HttpStatusCode.NotFound, form.StatusCode);
    }

    [Fact]
    public async Task The_admin_cannot_write_reviews()
    {
        var productId = await NewProductAsync();
        using var admin = await factory.CreateAdminClientAsync();

        var form = await admin.GetAsync($"/Reviews/Create?productId={productId}");

        Assert.Equal(HttpStatusCode.Redirect, form.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", form.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task A_customer_cannot_edit_or_delete_someone_elses_review()
    {
        var productId = await NewProductAsync();
        var author = await factory.RegisterCustomerAsync();
        var other = await factory.RegisterCustomerAsync();
        await author.WriteReviewAsync(productId);
        var reviewId = (await FindForModerationAsync(productId)).Id;

        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"/Reviews/Edit/{reviewId}")).StatusCode);
        var delete = await other.Client.SubmitFormAsync($"/Profile/Reviews", $"/Reviews/Delete/{reviewId}", new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.True(await factory.WithServiceAsync<IRepository<Review>, bool>(r => r.ExistsAsync(x => x.Id == reviewId)));
    }

    [Fact]
    public async Task Approving_a_review_edited_in_the_meantime_is_a_conflict()
    {
        var productId = await NewProductAsync();
        var customer = await factory.RegisterCustomerAsync();
        await customer.WriteReviewAsync(productId, text: "First version");
        var seenByAdmin = await FindForModerationAsync(productId);

        await customer.Client.SubmitFormAsync($"/Reviews/Edit/{seenByAdmin.Id}", new Dictionary<string, string>
        {
            ["Rating"] = "1",
            ["Title"] = "",
            ["Text"] = "Edited after the admin loaded the list",
        });

        var result = await factory.WithServiceAsync<IReviewModerationService, Result>(s => s.ApproveAsync(seenByAdmin.Id, seenByAdmin.ConcurrencyToken));
        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Equal(ReviewStatus.Pending, (await FindForModerationAsync(productId)).Status);
    }

    [Fact]
    public async Task Rejected_review_shows_the_reason_to_its_author_only()
    {
        var productId = await NewProductAsync();
        var customer = await factory.RegisterCustomerAsync();
        await customer.WriteReviewAsync(productId, text: "Rude text");
        var review = await FindForModerationAsync(productId);

        var result = await factory.WithServiceAsync<IReviewModerationService, Result>(s =>
            s.RejectAsync(review.Id, new RejectReviewRequest("Please stay polite", review.ConcurrencyToken)));
        Assert.True(result.IsSuccess);

        Assert.Contains("Please stay polite", await customer.Client.GetStringAsync("/Profile/Reviews"));
        using var visitor = factory.CreateClientWithoutRedirects();
        var page = await visitor.GetStringAsync($"/Products/Details/{productId}");
        Assert.DoesNotContain("Rude text", page);
        Assert.DoesNotContain("Please stay polite", page);
    }

    [Fact]
    public async Task Admin_rejects_a_pending_review_on_the_moderation_page_and_its_author_sees_the_reason()
    {
        var productId = await NewProductAsync();
        var customer = await factory.RegisterCustomerAsync();
        await customer.WriteReviewAsync(productId, text: "Shouting in capitals");
        var review = await FindForModerationAsync(productId, customer.DisplayName);
        using var admin = await factory.CreateAdminClientAsync();

        var pending = await admin.GetStringAsync($"/Admin/Reviews?search={Uri.EscapeDataString(customer.DisplayName)}");
        var reject = await admin.SubmitFormAsync("/Admin/Reviews", $"/Admin/Reviews/Reject/{review.Id}", new Dictionary<string, string>
        {
            ["reason"] = "Please write in normal case",
            ["concurrencyToken"] = review.ConcurrencyToken,
        });

        Assert.Contains("Shouting in capitals", pending);
        Assert.Equal(HttpStatusCode.Redirect, reject.StatusCode);
        Assert.Contains("The review was rejected.", await admin.GetStringAsync("/Admin/Reviews"));
        Assert.Equal(ReviewStatus.Rejected, (await FindForModerationAsync(productId, customer.DisplayName)).Status);
        Assert.Contains("Please write in normal case", await customer.Client.GetStringAsync("/Profile/Reviews"));
    }

    [Fact]
    public async Task Rejecting_with_a_token_from_before_a_change_is_refused_with_the_reason()
    {
        var productId = await NewProductAsync();
        var customer = await factory.RegisterCustomerAsync();
        await customer.WriteReviewAsync(productId);
        var opened = await FindForModerationAsync(productId, customer.DisplayName);
        await ApproveAsync(productId, customer.DisplayName); // meanwhile, e.g. through Claude
        using var admin = await factory.CreateAdminClientAsync();

        await admin.SubmitFormAsync("/Admin/Reviews", $"/Admin/Reviews/Reject/{opened.Id}", new Dictionary<string, string>
        {
            ["reason"] = "Too late",
            ["concurrencyToken"] = opened.ConcurrencyToken,
        });

        Assert.Contains("changed this review in the meantime", await admin.GetStringAsync("/Admin/Reviews"));
        Assert.Equal(ReviewStatus.Approved, (await FindForModerationAsync(productId, customer.DisplayName)).Status);
    }

    [Fact]
    public async Task Admin_deletes_a_review_and_the_product_page_no_longer_shows_it()
    {
        var productId = await NewProductAsync();
        var customer = await factory.RegisterCustomerAsync();
        await customer.WriteReviewAsync(productId, text: "Spam link here");
        await ApproveAsync(productId, customer.DisplayName);
        var review = await FindForModerationAsync(productId, customer.DisplayName);
        using var admin = await factory.CreateAdminClientAsync();

        var delete = await admin.SubmitFormAsync("/Admin/Reviews?status=all", $"/Admin/Reviews/Delete/{review.Id}", new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.Redirect, delete.StatusCode);
        Assert.Contains("The review was deleted.", await admin.GetStringAsync("/Admin/Reviews"));
        using var visitor = factory.CreateClientWithoutRedirects();
        Assert.DoesNotContain("Spam link here", await visitor.GetStringAsync($"/Products/Details/{productId}"));
        var left = await factory.WithServiceAsync<IReviewModerationService, PagedResult<ReviewModerationItemResponse>>(s =>
            s.GetPagedAsync(new ReviewModerationListRequest { Search = customer.DisplayName, PageSize = 100 }));
        Assert.DoesNotContain(left.Items, r => r.Id == review.Id);
    }

    [Fact]
    public async Task Posting_reviews_too_fast_is_limited()
    {
        // A second app instance on the same database, with a low limit just for this test.
        await using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:ReviewPermitLimit", "2"));
        var productId = await NewProductAsync();
        var client = limited.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = EShopWebApplicationFactory.BaseAddress });
        var password = $"Aa1!{Guid.NewGuid():N}";
        await client.SubmitFormAsync("/Account/Register", new Dictionary<string, string>
        {
            ["DisplayName"] = "Fast writer",
            ["Email"] = $"fast-{Guid.NewGuid():N}@test.local",
            ["Password"] = password,
            ["ConfirmPassword"] = password,
        });

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            // The token comes from the profile page: after the first review, the create form redirects to edit.
            var response = await client.SubmitFormAsync("/Profile", $"/Reviews/Create?productId={productId}", new Dictionary<string, string>
            {
                ["Rating"] = "4",
                ["Text"] = "Again and again",
            });
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }
}
