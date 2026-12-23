using System.Net;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// The admin's "Add stock" page. The lock is proven in <see cref="OrderingTests"/>, a lost commit answer in
/// <see cref="FailurePathTests"/>.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class AddStockTests(EShopWebApplicationFactory factory)
{
    private static string PagePath(Guid productId) => $"/Admin/Products/AddStock/{productId}";

    [Fact]
    public async Task A_sale_while_the_page_is_open_is_no_conflict()
    {
        var name = CatalogTestData.Unique("Mug");
        var productId = await NewProductAsync(name, stock: 5);
        using var admin = await factory.CreateAdminClientAsync();
        var page = await admin.GetStringAsync(PagePath(productId));
        Assert.Contains("In stock now: <strong>5</strong>", page, StringComparison.Ordinal);

        await SellAsync(productId, 2);
        // Posted with the token of the page opened before the sale, not with a fresh one.
        var added = await admin.PostAsync(PagePath(productId), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = HttpClientExtensions.InputValue(page, "__RequestVerificationToken"),
            ["Quantity"] = "20",
        }));

        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        Assert.Equal(23, await StockOfAsync(productId));
        var list = WebUtility.HtmlDecode(await admin.GetStringAsync(added.Headers.Location));
        Assert.Contains($"Added 20 to \"{name}\". 23 in stock now.", list, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("10001")]
    [InlineData("many")]
    public async Task A_wrong_quantity_shows_the_page_again_and_adds_nothing(string quantity)
    {
        var productId = await NewProductAsync(stock: 5);
        using var admin = await factory.CreateAdminClientAsync();

        var response = await admin.SubmitFormAsync(PagePath(productId), new Dictionary<string, string> { ["Quantity"] = quantity });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.NotEmpty(FormErrors.Of(html, "Quantity"));
        Assert.Contains("In stock now: <strong>5</strong>", html, StringComparison.Ordinal);
        Assert.Equal(5, await StockOfAsync(productId));
    }

    [Fact]
    public async Task The_admin_comes_back_to_the_filtered_list_but_never_to_another_site()
    {
        var name = CatalogTestData.Unique("Mug");
        var productId = await NewProductAsync(name, stock: 5);
        using var admin = await factory.CreateAdminClientAsync();
        var list = $"/Admin/Products?search={Uri.EscapeDataString(name)}";

        Assert.Contains($"href=\"{PagePath(productId)}?returnUrl=", await admin.GetStringAsync(list), StringComparison.Ordinal);
        var local = await admin.SubmitFormAsync(PagePath(productId), new Dictionary<string, string> { ["Quantity"] = "1", ["ReturnUrl"] = list });
        var foreign = await admin.SubmitFormAsync(
            PagePath(productId), new Dictionary<string, string> { ["Quantity"] = "1", ["ReturnUrl"] = "https://evil.example/" });

        Assert.Equal(list, local.Headers.Location!.OriginalString);
        Assert.Equal("/Admin/Products", foreign.Headers.Location!.OriginalString);
        var page = await admin.GetStringAsync($"{PagePath(productId)}?returnUrl={Uri.EscapeDataString("https://evil.example/")}");
        Assert.DoesNotContain("href=\"https://evil.example/", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_product_is_not_found()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var known = await NewProductAsync();

        var page = await admin.GetAsync(PagePath(Guid.NewGuid()));
        var post = await admin.SubmitFormAsync(
            PagePath(known), PagePath(Guid.NewGuid()), new Dictionary<string, string> { ["Quantity"] = "1" });

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (page.StatusCode, post.StatusCode));
    }

    [Fact]
    public async Task Additions_at_the_same_time_all_count()
    {
        var productId = await NewProductAsync(stock: 5);

        var added = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() =>
            factory.WithServiceAsync<IProductService, Result<StockAddedResponse>>(s => s.AddStockAsync(productId, new AddStockRequest(20))))));

        Assert.All(added, a => Assert.True(a.IsSuccess, a.IsFailure ? a.Error.Message : null));
        Assert.Equal([25, 45, 65, 85, 105], added.Select(a => a.Value.Stock).Order());
        Assert.Equal(105, await StockOfAsync(productId));
    }

    private async Task<Guid> NewProductAsync(string? name = null, int stock = 5) =>
        await factory.CreateProductAsync(await factory.CreateCategoryAsync(), name, stock: stock);

    private async Task SellAsync(Guid productId, int quantity)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var product = await scope.ServiceProvider.GetRequiredService<IRepository<Product>>().GetByIdAsync(productId);
        product!.DecreaseStock(quantity);
        Assert.True((await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync()).IsSuccess);
    }

    private async Task<int> StockOfAsync(Guid productId) =>
        (await factory.WithServiceAsync<IProductService, Result<ProductResponse>>(s => s.GetByIdAsync(productId))).Value.Stock;
}
