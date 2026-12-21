using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Application.Validations.Category;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Application.Tests.Services;

public sealed class CategoryServiceTests
{
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeCategoryRepository _categories;
    private readonly FakeRepository<Product> _products = new();

    public CategoryServiceTests() => _categories = new FakeCategoryRepository(_unitOfWork);

    private static UpdateCategoryRequest Update(string name, string? description = null, string token = FakeCategoryRepository.ValidToken) =>
        new(name, description, token);

    private CategoryService CreateService(bool validate = true) => new(_categories, _products, _unitOfWork,
        TestValidation.Use(new CreateCategoryRequestValidator(), validate), TestValidation.Use(new UpdateCategoryRequestValidator(), validate));

    [Fact]
    public async Task Create_adds_the_category_and_saves_once()
    {
        var result = await CreateService().CreateAsync(new CreateCategoryRequest("Lamps", null));

        Assert.True(result.IsSuccess);
        Assert.Equal(result.Value, Assert.Single(_categories.Items).Id);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Create_with_a_taken_name_fails_without_saving()
    {
        _categories.Items.Add(Category.Create("Lamps", null));

        var result = await CreateService().CreateAsync(new CreateCategoryRequest("Lamps", null));

        Assert.Equal("Category.NameTaken", result.Error.Code);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Create_with_an_invalid_name_returns_the_domain_error()
    {
        var result = await CreateService(validate: false).CreateAsync(new CreateCategoryRequest("   ", null));

        Assert.Equal(DomainErrorCodes.CategoryNameRequired, result.Error.Code);
        Assert.Empty(_categories.Items);
    }

    [Fact]
    public async Task Create_checks_the_request_first()
    {
        var result = await CreateService().CreateAsync(new CreateCategoryRequest("   ", null));

        TestValidation.AssertInvalid(result, nameof(CreateCategoryRequest.Name));
        Assert.Empty(_categories.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Update_checks_the_request_before_it_loads_the_category()
    {
        var result = await CreateService().UpdateAsync(Guid.NewGuid(), Update(" "));

        TestValidation.AssertInvalid(result, nameof(UpdateCategoryRequest.Name));
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_duplicate_reported_by_the_database_becomes_name_taken()
    {
        // Two requests at the same time: both pass the friendly check, the unique index stops the second.
        _unitOfWork.NextResult = Result.Failure(CommonErrors.Duplicate);

        var result = await CreateService().CreateAsync(new CreateCategoryRequest("Lamps", null));

        Assert.Equal("Category.NameTaken", result.Error.Code);
    }

    [Fact]
    public async Task Renaming_to_its_own_name_is_allowed()
    {
        var category = Category.Create("Lamps", null);
        _categories.Items.Add(category);

        var result = await CreateService().UpdateAsync(category.Id, Update("Lamps", "New text"));

        Assert.True(result.IsSuccess);
        Assert.Equal("New text", category.Description);
    }

    [Fact]
    public async Task Update_of_a_missing_category_is_not_found()
    {
        var result = await CreateService().UpdateAsync(Guid.NewGuid(), Update("Lamps"));

        Assert.Equal(CatalogErrors.CategoryNotFound, result.Error);
    }

    [Fact]
    public async Task An_update_made_on_an_older_version_is_a_conflict()
    {
        // Somebody else saved the category after this form was opened: the database refuses the stale version.
        var category = Category.Create("Lamps", null);
        _categories.Items.Add(category);
        const string staleToken = "AAAAAAAAB9A=";
        _categories.StaleTokens.Add(staleToken);

        var result = await CreateService().UpdateAsync(category.Id, Update("Lamps", "Mine", staleToken));

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    [Fact]
    public async Task An_unreadable_token_is_a_conflict_and_nothing_is_saved()
    {
        var category = Category.Create("Lamps", null);
        _categories.Items.Add(category);

        var result = await CreateService().UpdateAsync(category.Id, Update("Lamps", "Mine", token: "not base64!"));

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Null(category.Description);
    }

    [Fact]
    public async Task A_category_with_products_cannot_be_deleted()
    {
        var category = Category.Create("Lamps", null);
        _categories.Items.Add(category);
        _products.Items.Add(Product.Create("Desk lamp", null, 10m, 1, category));

        var result = await CreateService().DeleteAsync(category.Id);

        Assert.Equal(CatalogErrors.CategoryHasProducts, result.Error);
        Assert.Single(_categories.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task An_empty_category_is_deleted()
    {
        var category = Category.Create("Lamps", null);
        _categories.Items.Add(category);

        var result = await CreateService().DeleteAsync(category.Id);

        Assert.True(result.IsSuccess);
        Assert.Empty(_categories.Items);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }
}
