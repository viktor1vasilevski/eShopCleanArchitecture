using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>The generic <see cref="IRepository{T}"/> against real SQL Server, on the first real entity (Category).</summary>
[Collection(WebAppCollection.Name)]
public sealed class RepositoryTests(EShopWebApplicationFactory factory)
{
    private async Task<Category> AddCategoryAsync(string name)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var category = Category.Create(name, null);
        scope.ServiceProvider.GetRequiredService<IRepository<Category>>().Add(category);
        var saved = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        Assert.True(saved.IsSuccess);
        return category;
    }

    [Fact]
    public async Task Added_entity_can_be_loaded_by_id_in_another_scope()
    {
        var category = await AddCategoryAsync(CatalogTestData.Unique("Repo"));

        var loaded = await factory.WithServiceAsync<IRepository<Category>, Category?>(r => r.GetByIdAsync(category.Id));

        Assert.NotNull(loaded);
        Assert.Equal(category.Name.Value, loaded.Name.Value);
    }

    [Fact]
    public async Task Missing_id_returns_null()
    {
        var loaded = await factory.WithServiceAsync<IRepository<Category>, Category?>(r => r.GetByIdAsync(Guid.NewGuid()));

        Assert.Null(loaded);
    }

    [Fact]
    public async Task GetAsync_filters_orders_and_projects()
    {
        var marker = CatalogTestData.Unique("Order");
        await AddCategoryAsync($"{marker} B");
        await AddCategoryAsync($"{marker} A");

        var names = await factory.WithServiceAsync<IRepository<Category>, IReadOnlyList<string>>(r => r.GetAsync(
            c => c.Name.Value,
            filter: c => c.Name.Value.StartsWith(marker),
            orderBy: q => q.OrderBy(c => c.Name.Value)));

        Assert.Equal([$"{marker} A", $"{marker} B"], names);
    }

    [Fact]
    public async Task GetPagedAsync_counts_everything_and_returns_one_page()
    {
        var marker = CatalogTestData.Unique("Page");
        for (var i = 1; i <= 3; i++)
            await AddCategoryAsync($"{marker} {i}");

        var page = await factory.WithServiceAsync<IRepository<Category>, Application.Responses.Shared.PagedResult<string>>(r =>
            r.GetPagedAsync(
                new PagedRequest { Page = 2, PageSize = 2 },
                c => c.Name.Value,
                filter: c => c.Name.Value.StartsWith(marker),
                orderBy: q => q.OrderBy(c => c.Name.Value)));

        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.TotalPages);
        Assert.Equal([$"{marker} 3"], page.Items);
    }

    [Fact]
    public async Task Exists_and_count_use_the_predicate()
    {
        var marker = CatalogTestData.Unique("Count");
        await AddCategoryAsync($"{marker} 1");
        await AddCategoryAsync($"{marker} 2");

        var exists = await factory.WithServiceAsync<IRepository<Category>, bool>(r => r.ExistsAsync(c => c.Name.Value.StartsWith(marker)));
        var count = await factory.WithServiceAsync<IRepository<Category>, int>(r => r.CountAsync(c => c.Name.Value.StartsWith(marker)));

        Assert.True(exists);
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task Removed_entity_is_gone_after_saving()
    {
        var category = await AddCategoryAsync(CatalogTestData.Unique("Remove"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IRepository<Category>>();
            repository.Remove((await repository.GetByIdAsync(category.Id))!);
            Assert.True((await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync()).IsSuccess);
        }

        var exists = await factory.WithServiceAsync<IRepository<Category>, bool>(r => r.ExistsAsync(c => c.Id == category.Id));
        Assert.False(exists);
    }
}
