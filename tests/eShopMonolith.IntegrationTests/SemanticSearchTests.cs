using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// Search by meaning through SQL Server's vector type, with <see cref="FakeTextEmbedder"/> as the model: "warm" is close
/// to a wool jacket, far from a frying pan. Each test searches in a category of its own, because all tests share one
/// database.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class SemanticSearchTests(EShopWebApplicationFactory factory)
{
    [Fact]
    public async Task A_product_is_found_by_its_meaning_and_an_unrelated_one_is_not()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var jacket = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Wool jacket"));
        var pan = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Frying pan"));
        await factory.IndexProductSearchAsync();

        var found = await factory.SearchShopAsync("warm", categoryId);

        Assert.Contains(found.Items, p => p.Id == jacket);
        Assert.DoesNotContain(found.Items, p => p.Id == pan);
        Assert.Equal(1, found.TotalCount);
    }

    [Fact]
    public async Task A_search_in_another_language_finds_the_product()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var jacket = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Winter jacket"));
        await factory.IndexProductSearchAsync();

        var found = await factory.SearchShopAsync("топла јакна", categoryId);

        Assert.Equal(jacket, Assert.Single(found.Items).Id);
    }

    [Fact]
    public async Task Name_matches_come_first_then_the_closest_in_meaning()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var marker = CatalogTestData.Unique("Coat");
        var byMeaning = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Wool scarf"));
        var byName = await factory.CreateProductAsync(categoryId, $"{marker} hook");
        await factory.IndexProductSearchAsync();

        var found = await factory.SearchShopAsync(marker, categoryId);

        Assert.Equal([byName, byMeaning], found.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task A_hidden_product_is_never_found_by_meaning()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var hidden = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Wool socks"), active: false);
        await factory.IndexProductSearchAsync();

        var found = await factory.SearchShopAsync("warm", categoryId);

        Assert.DoesNotContain(found.Items, p => p.Id == hidden);
    }

    [Fact]
    public async Task Paging_counts_every_match_by_meaning()
    {
        var categoryId = await factory.CreateCategoryAsync();
        await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Wool jacket"));
        await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Winter coat"));
        await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Garden seeds"));
        await factory.IndexProductSearchAsync();

        var first = await factory.SearchShopAsync("warm", categoryId, page: 1, pageSize: 1);
        var second = await factory.SearchShopAsync("warm", categoryId, page: 2, pageSize: 1);

        Assert.Equal(2, first.TotalCount);
        Assert.NotEqual(Assert.Single(first.Items).Id, Assert.Single(second.Items).Id);
    }

    [Fact]
    public async Task A_renamed_product_gets_a_new_vector()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Garden seeds"));
        await factory.IndexProductSearchAsync();
        Assert.Empty((await factory.SearchShopAsync("warm", categoryId)).Items);

        var product = await GetProductAsync(productId);
        var renamed = await factory.WithServiceAsync<IProductService, Result>(s => s.UpdateAsync(productId, new UpdateProductRequest(
            CatalogTestData.Unique("Wool jacket"), product.Description, product.Price, product.Stock, product.CategoryId, product.ConcurrencyToken)));
        Assert.True(renamed.IsSuccess);
        await factory.IndexProductSearchAsync();

        Assert.Equal(productId, Assert.Single((await factory.SearchShopAsync("warm", categoryId)).Items).Id);
    }

    [Fact]
    public async Task Renaming_the_category_gives_its_products_a_new_vector()
    {
        // The category's name is part of each product's text: the comparison of texts catches it without any flag.
        var categoryId = await factory.CreateCategoryAsync(CatalogTestData.Unique("Kitchen"));
        var productId = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Thing"));
        await factory.IndexProductSearchAsync();
        Assert.Equal(productId, Assert.Single((await factory.SearchShopAsync("cooking", categoryId)).Items).Id);

        var category = await factory.WithServiceAsync<ICategoryService, Result<CategoryResponse>>(s => s.GetByIdAsync(categoryId));
        var renamed = await factory.WithServiceAsync<ICategoryService, Result>(s => s.UpdateAsync(categoryId,
            new UpdateCategoryRequest(CatalogTestData.Unique("Garden"), null, category.Value.ConcurrencyToken)));
        Assert.True(renamed.IsSuccess);
        await factory.IndexProductSearchAsync();

        Assert.Empty((await factory.SearchShopAsync("cooking", categoryId)).Items);
        Assert.Equal(productId, Assert.Single((await factory.SearchShopAsync("plant", categoryId)).Items).Id);
    }

    [Fact]
    public async Task Storing_a_vector_does_not_change_the_products_row_version()
    {
        // Otherwise an admin who opened the product before the background round would get a false conflict.
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Wool jacket"));
        var before = (await GetProductAsync(productId)).ConcurrencyToken;

        await factory.IndexProductSearchAsync();

        Assert.Equal(before, (await GetProductAsync(productId)).ConcurrencyToken);
    }

    [Fact]
    public async Task Deleting_a_product_deletes_its_vector()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Wool jacket"));
        await factory.IndexProductSearchAsync();
        Assert.Equal(1, await CountVectorsAsync(productId));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlAsync($"DELETE FROM Products WHERE Id = {productId}");
        }

        Assert.Equal(0, await CountVectorsAsync(productId));
    }

    [Fact]
    public async Task When_the_model_fails_the_search_works_by_name_and_says_so_in_the_log()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var name = CatalogTestData.Unique("Lamp");
        var productId = await factory.CreateProductAsync(categoryId, name);
        factory.Embedder.FailFor(name);

        var found = await factory.SearchShopAsync(name, categoryId);

        Assert.Equal(productId, Assert.Single(found.Items).Id);
        var entry = Assert.Single(factory.Logs.Entries,
            e => e.Level == LogLevel.Warning && e.Message.Contains("Search by meaning failed", StringComparison.Ordinal)
                && e.Exception is HttpRequestException hre && hre.Message.Contains("fake model", StringComparison.Ordinal));
        Assert.DoesNotContain(name, entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_shop_page_shows_a_product_found_by_meaning()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var name = CatalogTestData.Unique("Wool jacket");
        await factory.CreateProductAsync(categoryId, name);
        await factory.IndexProductSearchAsync();
        using var visitor = factory.CreateClientWithoutRedirects();

        var page = await visitor.GetStringAsync($"/?search=warm&categoryId={categoryId}");

        Assert.Contains($"shop-product-name\">{name}<", page);
    }

    private Task<ProductResponse> GetProductAsync(Guid id) =>
        factory.WithServiceAsync<IProductService, ProductResponse>(async s => (await s.GetByIdAsync(id)).Value);

    private async Task<int> CountVectorsAsync(Guid productId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM ProductSearchEmbeddings WHERE ProductId = {productId}")
            .SingleAsync();
    }
}
