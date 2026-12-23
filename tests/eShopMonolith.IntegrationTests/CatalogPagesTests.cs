using System.Net;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.IntegrationTests.Infrastructure;

namespace eShopMonolith.IntegrationTests;

[Collection(WebAppCollection.Name)]
public sealed class CatalogPagesTests(EShopWebApplicationFactory factory)
{
    [Theory]
    [InlineData("/Admin/Categories")]
    [InlineData("/Admin/Products")]
    [InlineData("/Admin/Account/ChangePassword")]
    public async Task Anonymous_users_cannot_reach_admin_pages(string path)
    {
        using var client = factory.CreateClientWithoutRedirects();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
    }

    [Theory]
    [InlineData("/?page=2147483647")]
    [InlineData("/Admin/Products?page=2147483647")]
    public async Task A_huge_page_number_shows_an_empty_page_instead_of_an_error(string path)
    {
        // Before the bound on PagedRequest.Page the row offset overflowed to a negative number: SQL error, 500.
        using var client = path.StartsWith("/Admin", StringComparison.Ordinal)
            ? await factory.CreateAdminClientAsync()
            : factory.CreateClientWithoutRedirects();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Saving_a_category_someone_else_changed_shows_the_conflict_and_keeps_their_change()
    {
        // The admin opens the edit form; meanwhile Claude (MCP) – here the service – renames the category.
        var categoryId = await factory.CreateCategoryAsync();
        using var client = await factory.CreateAdminClientAsync();
        var editPath = $"/Admin/Categories/Edit/{categoryId}";
        var openedToken = WebUtility.HtmlDecode(
            System.Text.RegularExpressions.Regex.Match(await client.GetStringAsync(editPath), "name=\"ConcurrencyToken\" value=\"([^\"]*)\"").Groups[1].Value);
        Assert.NotEmpty(openedToken);

        var otherName = CatalogTestData.Unique("Renamed by Claude");
        var other = await factory.WithServiceAsync<ICategoryService, Result>(s =>
            s.UpdateAsync(categoryId, new Application.Requests.Category.UpdateCategoryRequest(otherName, null, openedToken)));
        Assert.True(other.IsSuccess);

        var save = await client.SubmitFormAsync(editPath, new Dictionary<string, string>
        {
            ["Name"] = CatalogTestData.Unique("Renamed in the browser"),
            ["Description"] = "",
            ["ConcurrencyToken"] = openedToken,
        });

        Assert.Equal(HttpStatusCode.OK, save.StatusCode); // the form again, not a redirect
        Assert.Contains("changed by someone else", await save.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var saved = await factory.WithServiceAsync<ICategoryService, CategoryResponse>(async s => (await s.GetByIdAsync(categoryId)).Value);
        Assert.Equal(otherName, saved.Name);
    }

    [Fact]
    public async Task Category_edit_page_shows_how_many_products_it_has_with_a_link_to_them()
    {
        var categoryId = await factory.CreateCategoryAsync();
        await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Lamp"));
        await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Lamp"));
        using var client = await factory.CreateAdminClientAsync();

        var html = await client.GetStringAsync($"/Admin/Categories/Edit/{categoryId}");

        Assert.Contains("2 products in this category.", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/Admin/Products?categoryId={categoryId}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_creates_a_category_and_a_product_through_the_forms()
    {
        using var client = await factory.CreateAdminClientAsync();
        var categoryName = CatalogTestData.Unique("Garden");
        var productName = CatalogTestData.Unique("Hose");

        var createCategory = await client.SubmitFormAsync("/Admin/Categories/Create", new Dictionary<string, string>
        {
            ["Name"] = categoryName,
            ["Description"] = "",
        });
        Assert.Equal(HttpStatusCode.Redirect, createCategory.StatusCode);

        var categoryId = await FindCategoryIdAsync(categoryName);
        var createProduct = await client.SubmitFormAsync("/Admin/Products/Create", new Dictionary<string, string>
        {
            ["Name"] = productName,
            ["CategoryId"] = categoryId.ToString(),
            ["Price"] = "19.99",
            ["Stock"] = "4",
            ["Description"] = "",
        });
        Assert.Equal(HttpStatusCode.Redirect, createProduct.StatusCode);

        var list = await client.GetStringAsync($"/Admin/Products?search={Uri.EscapeDataString(productName)}");
        Assert.Contains(productName, list);
        Assert.Contains("$19.99", list);
    }

    [Fact]
    public async Task Invalid_product_form_shows_the_errors()
    {
        using var client = await factory.CreateAdminClientAsync();
        var categoryId = await factory.CreateCategoryAsync();

        var response = await client.SubmitFormAsync("/Admin/Products/Create", new Dictionary<string, string>
        {
            ["Name"] = "",
            ["CategoryId"] = categoryId.ToString(),
            ["Price"] = "0",
            ["Stock"] = "1",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal("Name is required.", FormErrors.Of(html, "Name"));
        Assert.StartsWith("Price must be", FormErrors.Of(html, "Price"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_product_form_that_cannot_be_read_saves_nothing()
    {
        using var client = await factory.CreateAdminClientAsync();
        var categoryId = await factory.CreateCategoryAsync();
        var name = CatalogTestData.Unique("Unreadable");

        // "many" is no number: the request would carry a placeholder stock, so the use case must not see it.
        var response = await client.SubmitFormAsync("/Admin/Products/Create", new Dictionary<string, string>
        {
            ["Name"] = name,
            ["CategoryId"] = categoryId.ToString(),
            ["Price"] = "5",
            ["Stock"] = "many",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEmpty(FormErrors.Of(await response.Content.ReadAsStringAsync(), "Stock"));
        var found = await factory.WithServiceAsync<IProductService, PagedResult<ProductListItemResponse>>(
            s => s.GetPagedAsync(new ProductListRequest { Search = name }));
        Assert.Equal(0, found.TotalCount);
    }

    [Fact]
    public async Task Hidden_product_disappears_from_the_shop()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var name = CatalogTestData.Unique("Chair");
        var productId = await factory.CreateProductAsync(categoryId, name);
        using var admin = await factory.CreateAdminClientAsync();
        using var visitor = factory.CreateClientWithoutRedirects();

        Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync($"/Products/Details/{productId}")).StatusCode);

        var hide = await admin.SubmitFormAsync("/Admin/Products", $"/Admin/Products/Deactivate/{productId}", new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.Redirect, hide.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/Products/Details/{productId}")).StatusCode);
        // The search box repeats the search text, so look for the product card's name element.
        Assert.DoesNotContain($"shop-product-name\">{name}<", await visitor.GetStringAsync($"/?search={Uri.EscapeDataString(name)}"));
    }

    [Fact]
    public async Task Shop_shows_active_products_and_filters_by_category()
    {
        var marker = CatalogTestData.Unique("Shelf");
        var oneCategory = await factory.CreateCategoryAsync();
        var otherCategory = await factory.CreateCategoryAsync();
        await factory.CreateProductAsync(oneCategory, $"{marker} oak");
        await factory.CreateProductAsync(otherCategory, $"{marker} pine");
        await factory.CreateProductAsync(oneCategory, $"{marker} hidden", active: false);
        using var visitor = factory.CreateClientWithoutRedirects();

        var all = await visitor.GetStringAsync($"/?search={Uri.EscapeDataString(marker)}");
        var filtered = await visitor.GetStringAsync($"/?search={Uri.EscapeDataString(marker)}&categoryId={oneCategory}");

        Assert.Contains($"{marker} oak", all);
        Assert.Contains($"{marker} pine", all);
        Assert.DoesNotContain($"{marker} hidden", all);
        Assert.Contains($"{marker} oak", filtered);
        Assert.DoesNotContain($"{marker} pine", filtered);
    }

    [Fact]
    public async Task Searching_too_fast_is_limited_but_browsing_is_not()
    {
        // A second app instance on the same database, with a low limit just for this test.
        await using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:SearchPermitLimit", "2"));
        using var visitor = limited.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 2; i++)
            statuses.Add((await visitor.GetAsync($"/?search=lamp{i}")).StatusCode);
        var refused = await visitor.GetAsync("/?search=lamp2");
        statuses.Add(refused.StatusCode);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
        Assert.Contains("Please wait a minute and try again.", await refused.Content.ReadAsStringAsync());
        // "Back to the shop" on that page must work.
        Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task An_empty_search_does_not_count_towards_the_search_limit()
    {
        await using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:SearchPermitLimit", "1"));
        using var visitor = limited.CreateClient();

        foreach (var path in new[] { "/", "/?search=", "/?search=%20", "/?page=2" })
            Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync(path)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync("/?search=lamp")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await visitor.GetAsync("/?search=lamp")).StatusCode);
    }

    [Fact]
    public async Task Unknown_product_is_not_found()
    {
        using var visitor = factory.CreateClientWithoutRedirects();

        var response = await visitor.GetAsync($"/Products/Details/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Admin_finds_an_empty_category_in_the_list_and_deletes_it()
    {
        var name = CatalogTestData.Unique("Empty shelf");
        var categoryId = await factory.CreateCategoryAsync(name);
        using var admin = await factory.CreateAdminClientAsync();
        var deletePath = $"/Admin/Categories/Delete/{categoryId}";

        var list = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Admin/Categories?search={Uri.EscapeDataString(name)}"));
        var confirmation = WebUtility.HtmlDecode(await admin.GetStringAsync(deletePath));
        var delete = await admin.SubmitFormAsync(deletePath, new Dictionary<string, string>());

        Assert.Contains(name, list);
        Assert.Contains(name, confirmation);
        Assert.Equal("/Admin/Categories", delete.Headers.Location?.OriginalString);
        Assert.Contains($"Category \"{name}\" was deleted.", WebUtility.HtmlDecode(await admin.GetStringAsync("/Admin/Categories")));
        Assert.True((await factory.WithServiceAsync<ICategoryService, Result<CategoryResponse>>(s => s.GetByIdAsync(categoryId))).IsFailure);
    }

    [Fact]
    public async Task A_category_with_products_is_not_deleted_and_the_admin_is_told_why()
    {
        var categoryId = await factory.CreateCategoryAsync();
        await factory.CreateProductAsync(categoryId);
        using var admin = await factory.CreateAdminClientAsync();
        var deletePath = $"/Admin/Categories/Delete/{categoryId}";

        var delete = await admin.SubmitFormAsync(deletePath, new Dictionary<string, string>());

        Assert.Equal("/Admin/Categories", delete.Headers.Location?.OriginalString);
        Assert.Contains("The category still has products.", await admin.GetStringAsync("/Admin/Categories"));
        Assert.True((await factory.WithServiceAsync<ICategoryService, Result<CategoryResponse>>(s => s.GetByIdAsync(categoryId))).IsSuccess);
    }

    private async Task<Guid> FindCategoryIdAsync(string name)
    {
        var page = await factory.WithServiceAsync<ICategoryService, PagedResult<CategoryListItemResponse>>(s =>
            s.GetPagedAsync(new Application.Requests.Category.CategoryListRequest { Search = name }));
        return Assert.Single(page.Items).Id;
    }
}
