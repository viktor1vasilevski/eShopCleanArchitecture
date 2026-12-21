using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Application.Validations.Discount;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Application.Tests.Services;

public sealed class DiscountAdminServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);

    private readonly FakeDiscountRepository _discounts = new();
    private readonly FakeRepository<Product> _products = new();
    private readonly FakeRepository<Category> _categories = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly Category _lamps = Category.Create("Lamps", null);
    private readonly Product _lamp;

    public DiscountAdminServiceTests()
    {
        _lamp = Product.Create("Lamp", null, 10m, 5, _lamps);
        _categories.Items.Add(_lamps);
        _products.Items.Add(_lamp);
    }

    private DiscountAdminService CreateService(bool validate = true) =>
        new(_discounts, _products, _categories, _unitOfWork, new FakeTimeProvider(Now),
            TestValidation.Use(new CreateDiscountRequestValidator(), validate), TestValidation.Use(new UpdateDiscountRequestValidator(), validate));

    private static CreateDiscountRequest NewRequest(DiscountScope scope, Guid targetId) =>
        new("Spring", DiscountType.Percentage, 20, scope, targetId, Now, Now.AddDays(7));

    private static UpdateDiscountRequest UpdateRequest(DiscountScope scope, Guid targetId, string token = FakeDiscountRepository.ValidToken) =>
        new("Winter", DiscountType.FixedAmount, 2, scope, targetId, Now, null, token);

    private Discount ExistingDiscount(DateTime? startsAtUtc = null, DateTime? endsAtUtc = null, string name = "Spring")
    {
        var discount = Discount.Create(name, DiscountType.Percentage, 20, _lamp, null, startsAtUtc ?? Now.AddDays(-1), endsAtUtc);
        _discounts.Items.Add(discount);
        return discount;
    }

    [Fact]
    public async Task A_discount_for_a_product_is_created_and_saved()
    {
        var result = await CreateService().CreateAsync(NewRequest(DiscountScope.Product, _lamp.Id));

        Assert.True(result.IsSuccess);
        var discount = Assert.Single(_discounts.Items);
        Assert.Equal(result.Value, discount.Id);
        Assert.Equal(_lamp.Id, discount.ProductId);
        Assert.Null(discount.CategoryId);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_discount_for_a_category_is_created_and_saved()
    {
        var result = await CreateService().CreateAsync(NewRequest(DiscountScope.Category, _lamps.Id));

        Assert.True(result.IsSuccess);
        var discount = Assert.Single(_discounts.Items);
        Assert.Equal(_lamps.Id, discount.CategoryId);
        Assert.Null(discount.ProductId);
    }

    [Theory]
    [InlineData(DiscountScope.Product)]
    [InlineData(DiscountScope.Category)]
    public async Task A_missing_target_is_not_found(DiscountScope scope)
    {
        var result = await CreateService().CreateAsync(NewRequest(scope, Guid.NewGuid()));

        var expected = scope == DiscountScope.Product ? CatalogErrors.ProductNotFound : CatalogErrors.CategoryNotFound;
        Assert.Equal(expected, result.Error);
        Assert.Empty(_discounts.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Create_checks_the_request_first()
    {
        var request = NewRequest(DiscountScope.Product, _lamp.Id) with { EndsAtUtc = Now.AddDays(-1) };

        var result = await CreateService().CreateAsync(request);

        TestValidation.AssertInvalid(result, nameof(CreateDiscountRequest.EndsAtUtc));
        Assert.Empty(_discounts.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Update_checks_the_request_and_changes_nothing()
    {
        var discount = ExistingDiscount();

        var result = await CreateService().UpdateAsync(discount.Id, UpdateRequest(DiscountScope.Product, _lamp.Id) with { Value = -1 });

        TestValidation.AssertInvalid(result, nameof(UpdateDiscountRequest.Value));
        Assert.Equal("Spring", discount.Name.Value);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_scope_that_is_neither_product_nor_category_needs_a_target()
    {
        var result = await CreateService(validate: false).CreateAsync(NewRequest((DiscountScope)99, _lamp.Id));

        Assert.Equal(DomainErrorCodes.DiscountTargetRequired, result.Error.Code);
    }

    [Fact]
    public async Task A_broken_domain_rule_is_returned_and_nothing_is_saved()
    {
        var request = NewRequest(DiscountScope.Product, _lamp.Id) with { EndsAtUtc = Now.AddDays(-1) };

        var result = await CreateService(validate: false).CreateAsync(request);

        Assert.Equal(DomainErrorCodes.DiscountDatesInvalid, result.Error.Code);
        Assert.Empty(_discounts.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_save_that_fails_returns_its_error_instead_of_an_id()
    {
        _unitOfWork.NextResult = Result.Failure(CommonErrors.Duplicate);

        var result = await CreateService().CreateAsync(NewRequest(DiscountScope.Product, _lamp.Id));

        Assert.Equal(CommonErrors.Duplicate, result.Error);
    }

    [Fact]
    public async Task An_update_can_move_the_discount_from_a_product_to_a_category()
    {
        var discount = ExistingDiscount();

        var result = await CreateService().UpdateAsync(discount.Id, UpdateRequest(DiscountScope.Category, _lamps.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal("Winter", discount.Name.Value);
        Assert.Equal(DiscountScope.Category, discount.Scope);
        Assert.Null(discount.ProductId);
        Assert.Equal(_lamps.Id, discount.CategoryId);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task An_update_with_an_unreadable_token_is_a_conflict_and_changes_nothing()
    {
        var discount = ExistingDiscount();

        var result = await CreateService().UpdateAsync(
            discount.Id, UpdateRequest(DiscountScope.Category, _lamps.Id, ConcurrencyTokens.Invalid));

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Equal("Spring", discount.Name.Value);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task An_update_to_a_missing_target_changes_nothing()
    {
        var discount = ExistingDiscount();

        var result = await CreateService().UpdateAsync(discount.Id, UpdateRequest(DiscountScope.Product, Guid.NewGuid()));

        Assert.Equal(CatalogErrors.ProductNotFound, result.Error);
        Assert.Equal(_lamp.Id, discount.ProductId);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Changing_or_deleting_an_unknown_discount_is_not_found()
    {
        var service = CreateService();

        Assert.Equal(DiscountErrors.NotFound, (await service.UpdateAsync(Guid.NewGuid(), UpdateRequest(DiscountScope.Product, _lamp.Id))).Error);
        Assert.Equal(DiscountErrors.NotFound, (await service.SetEnabledAsync(Guid.NewGuid(), false)).Error);
        Assert.Equal(DiscountErrors.NotFound, (await service.DeleteAsync(Guid.NewGuid())).Error);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_discount_can_be_disabled_and_enabled_again()
    {
        var discount = ExistingDiscount();

        await CreateService().SetEnabledAsync(discount.Id, false);
        Assert.False(discount.IsEnabled);

        await CreateService().SetEnabledAsync(discount.Id, true);
        Assert.True(discount.IsEnabled);
        Assert.Equal(2, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Deleting_removes_the_discount()
    {
        var discount = ExistingDiscount();

        var result = await CreateService().DeleteAsync(discount.Id);

        Assert.True(result.IsSuccess);
        Assert.Empty(_discounts.Items);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task The_list_shows_the_targets_name()
    {
        ExistingDiscount();

        var page = await CreateService().GetPagedAsync(new DiscountListRequest());

        var item = Assert.Single(page.Items);
        Assert.Equal(_lamp.Id, item.TargetId);
        Assert.Equal("Lamp", item.TargetName);
    }

    [Fact]
    public async Task The_status_in_the_list_and_its_filter_follow_the_same_rules_as_the_entity()
    {
        // The list computes the status in SQL; it must never disagree with Discount.GetStatus.
        // The edges: the start is inclusive, the end is exclusive.
        var active = ExistingDiscount(startsAtUtc: Now, name: "Starts now");
        var scheduled = ExistingDiscount(startsAtUtc: Now.AddTicks(1), name: "Starts later");
        var expired = ExistingDiscount(endsAtUtc: Now, name: "Ended now");
        var disabled = ExistingDiscount(name: "Switched off");
        disabled.Disable();
        var service = CreateService();

        var all = await service.GetPagedAsync(new DiscountListRequest());

        foreach (var discount in new[] { active, scheduled, expired, disabled })
        {
            var status = discount.GetStatus(Now);
            Assert.Equal(status, all.Items.Single(i => i.Id == discount.Id).Status);
            var filtered = await service.GetPagedAsync(new DiscountListRequest { Status = status });
            Assert.Equal(discount.Id, Assert.Single(filtered.Items).Id);
        }

        Assert.Equal(
            [DiscountStatus.Active, DiscountStatus.Scheduled, DiscountStatus.Expired, DiscountStatus.Disabled],
            new[] { active, scheduled, expired, disabled }.Select(d => d.GetStatus(Now)));
    }

    [Fact]
    public async Task The_list_searches_the_name()
    {
        ExistingDiscount(name: "Spring sale");
        var winter = ExistingDiscount(name: "Winter sale");

        var page = await CreateService().GetPagedAsync(new DiscountListRequest { Search = "Winter" });

        Assert.Equal(winter.Id, Assert.Single(page.Items).Id);
    }
}
