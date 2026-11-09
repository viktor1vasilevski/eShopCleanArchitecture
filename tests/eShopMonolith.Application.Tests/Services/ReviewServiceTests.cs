using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Tests.Services;

public sealed class ReviewServiceTests
{
    private const string AnaUserId = "user-ana";
    private const string BoUserId = "user-bo";

    private readonly FakeRepository<Review> _reviews = new();
    private readonly FakeRepository<Product> _products = new();
    private readonly FakeRepository<Customer> _customers = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly Product _lamp = Product.Create("Lamp", null, 10m, 1, Category.Create("Lamps", null));
    private readonly Customer _ana = Customer.Create(AnaUserId, "Ana");
    private readonly Customer _bo = Customer.Create(BoUserId, "Bo");

    private static readonly ReviewRequest Good = new(5, "Great", "Bright and cheap.");

    public ReviewServiceTests()
    {
        _products.Items.Add(_lamp);
        _customers.Items.AddRange([_ana, _bo]);
    }

    private ReviewService CreateService() => new(_reviews, _products, _customers, _unitOfWork);

    [Fact]
    public async Task A_customer_writes_a_pending_review()
    {
        var result = await CreateService().CreateAsync(AnaUserId, _lamp.Id, Good);

        Assert.True(result.IsSuccess);
        var review = Assert.Single(_reviews.Items);
        Assert.Equal(ReviewStatus.Pending, review.Status);
        Assert.Same(_ana, review.Customer);
    }

    [Fact]
    public async Task A_user_without_a_customer_cannot_review()
    {
        // The admin has no Customer row.
        var result = await CreateService().CreateAsync("admin-user", _lamp.Id, Good);

        Assert.Equal(ReviewErrors.NotACustomer, result.Error);
    }

    [Fact]
    public async Task A_second_review_of_the_same_product_is_refused()
    {
        var service = CreateService();
        await service.CreateAsync(AnaUserId, _lamp.Id, Good);

        var second = await service.CreateAsync(AnaUserId, _lamp.Id, Good);

        Assert.Equal(ReviewErrors.AlreadyReviewed, second.Error);
        Assert.Single(_reviews.Items);
    }

    [Fact]
    public async Task A_hidden_or_missing_product_cannot_be_reviewed()
    {
        _lamp.Deactivate();
        var service = CreateService();

        var hidden = await service.CreateAsync(AnaUserId, _lamp.Id, Good);
        var missing = await service.CreateAsync(AnaUserId, Guid.NewGuid(), Good);

        Assert.Equal(ReviewErrors.ProductNotAvailable.Code, hidden.Error.Code);
        Assert.Equal(ReviewErrors.ProductNotAvailable, missing.Error);
    }

    [Fact]
    public async Task A_race_caught_by_the_unique_index_becomes_already_reviewed()
    {
        _unitOfWork.NextResult = Result.Failure(CommonErrors.Duplicate);

        var result = await CreateService().CreateAsync(AnaUserId, _lamp.Id, Good);

        Assert.Equal(ReviewErrors.AlreadyReviewed, result.Error);
    }

    [Fact]
    public async Task Someone_elses_review_is_not_found()
    {
        var service = CreateService();
        var created = await service.CreateAsync(AnaUserId, _lamp.Id, Good);

        var edit = await service.UpdateAsync(BoUserId, created.Value, Good);
        var delete = await service.DeleteAsync(BoUserId, created.Value);

        Assert.Equal(ReviewErrors.NotFound, edit.Error);
        Assert.Equal(ReviewErrors.NotFound, delete.Error);
        Assert.Single(_reviews.Items);
    }

    [Fact]
    public async Task Editing_own_approved_review_sends_it_back_to_moderation()
    {
        var service = CreateService();
        var created = await service.CreateAsync(AnaUserId, _lamp.Id, Good);
        _reviews.Items[0].Approve();

        var result = await service.UpdateAsync(AnaUserId, created.Value, new ReviewRequest(3, null, "Changed"));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReviewStatus.Pending, _reviews.Items[0].Status);
    }
}

public sealed class CustomerServiceTests
{
    [Fact]
    public async Task Rename_changes_the_one_stored_name()
    {
        var customers = new FakeRepository<Customer>();
        var ana = Customer.Create("user-ana", "Ana");
        customers.Items.Add(ana);
        var unitOfWork = new FakeUnitOfWork();

        var result = await new CustomerService(customers, unitOfWork).ChangeDisplayNameAsync("user-ana", new ChangeDisplayNameRequest("Ana P."));

        Assert.True(result.IsSuccess);
        Assert.Equal("Ana P.", ana.DisplayName.Value);
        Assert.Equal(1, unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_user_without_a_customer_cannot_rename()
    {
        var result = await new CustomerService(new FakeRepository<Customer>(), new FakeUnitOfWork())
            .ChangeDisplayNameAsync("admin-user", new ChangeDisplayNameRequest("Admin"));

        Assert.Equal(AccountErrors.NotACustomer, result.Error);
    }
}
