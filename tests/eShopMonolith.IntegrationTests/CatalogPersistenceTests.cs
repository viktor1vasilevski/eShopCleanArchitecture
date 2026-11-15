using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>What only the database can guarantee: audit timestamps, unique index, foreign key, row version.</summary>
[Collection(WebAppCollection.Name)]
public sealed class CatalogPersistenceTests(EShopWebApplicationFactory factory)
{
    private Task<Category?> LoadCategoryAsync(Guid id) =>
        factory.WithServiceAsync<IRepository<Category>, Category?>(r => r.GetByIdAsync(id));

    [Fact]
    public async Task Created_entity_gets_a_creation_time_and_no_update_time()
    {
        var before = DateTime.UtcNow.AddSeconds(-5);

        var category = await LoadCategoryAsync(await factory.CreateCategoryAsync());

        Assert.NotNull(category);
        Assert.InRange(category.CreatedAtUtc, before, DateTime.UtcNow.AddSeconds(5));
        Assert.Equal(DateTimeKind.Utc, category.CreatedAtUtc.Kind);
        Assert.Null(category.UpdatedAtUtc);
    }

    [Fact]
    public async Task Replacing_only_a_value_object_still_sets_the_update_time()
    {
        // Rename replaces the owned CategoryName; the owner itself stays "Unchanged" for EF Core.
        var id = await factory.CreateCategoryAsync();
        var created = (await LoadCategoryAsync(id))!.CreatedAtUtc;

        var result = await factory.WithServiceAsync<ICategoryService, Result>(async s =>
        {
            var token = (await s.GetByIdAsync(id)).Value.ConcurrencyToken;
            return await s.UpdateAsync(id, new UpdateCategoryRequest(CatalogTestData.Unique("Renamed"), null, token));
        });
        Assert.True(result.IsSuccess);

        var category = await LoadCategoryAsync(id);
        Assert.NotNull(category!.UpdatedAtUtc);
        Assert.Equal(created, category.CreatedAtUtc);
        Assert.True(category.UpdatedAtUtc >= created);
    }

    [Fact]
    public async Task Unique_index_rejects_the_same_name_in_another_case()
    {
        // Bypass the service's friendly check: this is what happens when two requests race.
        var name = CatalogTestData.Unique("Lamps");
        await factory.CreateCategoryAsync(name);

        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IRepository<Category>>().Add(Category.Create(name.ToUpperInvariant(), null));
        var saved = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();

        Assert.Equal(CommonErrors.Duplicate, saved.Error);
    }

    [Fact]
    public async Task Service_rejects_a_duplicate_category_name()
    {
        var name = CatalogTestData.Unique("Desks");
        await factory.CreateCategoryAsync(name);

        var result = await factory.WithServiceAsync<ICategoryService, Result<Guid>>(s =>
            s.CreateAsync(new CreateCategoryRequest(name, null)));

        Assert.Equal("Category.NameTaken", result.Error.Code);
    }

    [Fact]
    public async Task Category_with_products_is_not_deleted()
    {
        var categoryId = await factory.CreateCategoryAsync();
        await factory.CreateProductAsync(categoryId);

        var result = await factory.WithServiceAsync<ICategoryService, Result>(s => s.DeleteAsync(categoryId));

        Assert.Equal(CatalogErrors.CategoryHasProducts, result.Error);
        Assert.NotNull(await LoadCategoryAsync(categoryId));
    }

    [Fact]
    public async Task Foreign_key_stops_a_delete_that_skips_the_check()
    {
        var categoryId = await factory.CreateCategoryAsync();
        await factory.CreateProductAsync(categoryId);

        await using var scope = factory.Services.CreateAsyncScope();
        var categories = scope.ServiceProvider.GetRequiredService<IRepository<Category>>();
        categories.Remove((await categories.GetByIdAsync(categoryId))!);
        var saved = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();

        Assert.Equal(CommonErrors.InUse, saved.Error);
    }

    [Theory]
    [InlineData("UPDATE [Products] SET [Stock] = -1 WHERE [Id] = @id")]
    [InlineData("UPDATE [Products] SET [Price] = 0 WHERE [Id] = @id")]
    public async Task Check_constraints_stop_hand_written_sql_that_breaks_a_domain_rule(string sql)
    {
        // The domain never writes such values; the database keeps them out of reach of any other writer too.
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var exception = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlRawAsync(sql, new SqlParameter("@id", productId)));

        Assert.Equal(547, exception.Number); // constraint violation
        Assert.Contains("CK_Products_", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Second_save_with_a_stale_token_is_a_concurrency_conflict()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId);
        var opened = await GetForEditAsync(productId);

        // Two admins opened the same form; the first one saves a new price.
        var first = await UpdatePriceAsync(opened, 20m);
        var second = await UpdatePriceAsync(opened, 30m);

        Assert.True(first.IsSuccess);
        Assert.Equal(CommonErrors.ConcurrencyConflict, second.Error);
        Assert.Equal(20m, (await GetForEditAsync(productId)).Price);
    }

    [Fact]
    public async Task Moving_a_product_changes_its_category()
    {
        var fromId = await factory.CreateCategoryAsync();
        var toId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(fromId);
        var product = await GetForEditAsync(productId);

        var result = await factory.WithServiceAsync<IProductService, Result>(s => s.UpdateAsync(productId,
            new UpdateProductRequest(product.Name, null, product.Price, product.Stock, toId, product.ConcurrencyToken)));

        Assert.True(result.IsSuccess);
        Assert.Equal(toId, (await GetForEditAsync(productId)).CategoryId);
    }

    private async Task<ProductResponse> GetForEditAsync(Guid productId) =>
        (await factory.WithServiceAsync<IProductService, Result<ProductResponse>>(s => s.GetByIdAsync(productId))).Value;

    private Task<Result> UpdatePriceAsync(ProductResponse opened, decimal price) =>
        factory.WithServiceAsync<IProductService, Result>(s => s.UpdateAsync(opened.Id,
            new UpdateProductRequest(opened.Name, opened.Description, price, opened.Stock, opened.CategoryId, opened.ConcurrencyToken)));
}
