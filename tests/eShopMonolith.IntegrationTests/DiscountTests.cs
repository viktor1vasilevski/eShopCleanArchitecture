using System.Globalization;
using System.Net;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;
using eShopMonolith.IntegrationTests.Infrastructure;

namespace eShopMonolith.IntegrationTests;

[Collection(WebAppCollection.Name)]
public sealed class DiscountTests(EShopWebApplicationFactory factory)
{
    private static DateTime Yesterday => DateTime.UtcNow.AddDays(-1);

    private Task<CatalogProductDetailsResponse> ShopProductAsync(Guid productId) =>
        factory.WithServiceAsync<ICatalogService, CatalogProductDetailsResponse>(async s => (await s.GetProductAsync(productId)).Value);

    private Task<Result<Guid>> CreateDiscountAsync(
        DiscountScope scope, Guid targetId, DiscountType type, decimal value, DateTime? start = null, DateTime? end = null, string? name = null) =>
        factory.WithServiceAsync<IDiscountAdminService, Result<Guid>>(s => s.CreateAsync(new CreateDiscountRequest(
            name ?? CatalogTestData.Unique("Sale"), type, value, scope, targetId, start ?? Yesterday, end)));

    [Fact]
    public async Task Admin_creates_a_discount_through_the_form_and_the_shop_shows_it()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, price: 200m);
        var name = CatalogTestData.Unique("Winter");
        using var admin = await factory.CreateAdminClientAsync();

        var create = await admin.SubmitFormAsync("/Admin/Discounts/Create", new Dictionary<string, string>
        {
            ["Name"] = name,
            ["Type"] = DiscountType.Percentage.ToString(),
            ["Value"] = "25",
            ["Scope"] = DiscountScope.Product.ToString(),
            ["ProductId"] = productId.ToString(),
            ["StartsAt"] = DateTime.UtcNow.AddDays(-2).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
        });

        Assert.Equal(HttpStatusCode.Redirect, create.StatusCode);
        var product = await ShopProductAsync(productId);
        Assert.Equal(150m, product.Price.FinalPrice);
        Assert.Equal(name, product.Price.DiscountName);
        using var visitor = factory.CreateClientWithoutRedirects();
        var page = await visitor.GetStringAsync($"/Products/Details/{productId}");
        Assert.Contains("$150.00", page);
        Assert.Contains("-25%", page);
    }

    [Fact]
    public async Task The_use_case_s_errors_go_to_the_form_s_own_fields()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var startsAt = DateTime.UtcNow.AddDays(2);

        // The request names them TargetId and EndsAtUtc; the form ProductId and EndsAt.
        var response = await admin.SubmitFormAsync("/Admin/Discounts/Create", new Dictionary<string, string>
        {
            ["Name"] = CatalogTestData.Unique("Backwards"),
            ["Type"] = DiscountType.Percentage.ToString(),
            ["Value"] = "10",
            ["Scope"] = DiscountScope.Product.ToString(),
            ["StartsAt"] = startsAt.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            ["EndsAt"] = startsAt.AddDays(-1).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.NotEmpty(FormErrors.Of(html, "ProductId"));
        Assert.NotEmpty(FormErrors.Of(html, "EndsAt"));
        Assert.Empty(FormErrors.AtTheTop(html));
    }

    [Fact]
    public async Task A_category_discount_also_applies_to_a_product_added_later()
    {
        var categoryId = await factory.CreateCategoryAsync();
        Assert.True((await CreateDiscountAsync(DiscountScope.Category, categoryId, DiscountType.FixedAmount, 30m)).IsSuccess);

        var productId = await factory.CreateProductAsync(categoryId, price: 100m);

        Assert.Equal(70m, (await ShopProductAsync(productId)).Price.FinalPrice);
    }

    [Fact]
    public async Task Expired_and_disabled_discounts_are_ignored()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, price: 100m);
        await CreateDiscountAsync(DiscountScope.Product, productId, DiscountType.Percentage, 50, start: DateTime.UtcNow.AddDays(-10), end: DateTime.UtcNow.AddDays(-1));
        var disabled = await CreateDiscountAsync(DiscountScope.Product, productId, DiscountType.Percentage, 40);
        await factory.WithServiceAsync<IDiscountAdminService, Result>(s => s.SetEnabledAsync(disabled.Value, isEnabled: false));

        Assert.False((await ShopProductAsync(productId)).Price.HasDiscount);
    }

    [Fact]
    public async Task Checkout_freezes_the_discount_later_changes_do_not_touch_the_order()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, price: 50m);
        var name = CatalogTestData.Unique("Flash");
        var discountId = (await CreateDiscountAsync(DiscountScope.Product, productId, DiscountType.FixedAmount, 10m, name: name)).Value;
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId, 2);

        var checkout = await customer.CheckoutAsync();
        var orderId = Guid.Parse(checkout.Headers.Location!.OriginalString["/Orders/Details/".Length..]);
        await factory.WithServiceAsync<IDiscountAdminService, Result>(s => s.DeleteAsync(discountId));

        var order = await factory.WithServiceAsync<IOrderAdminService, OrderDetailsResponse>(async s => (await s.GetAsync(orderId)).Value);
        var line = Assert.Single(order.Lines);
        Assert.Equal(40m, line.UnitPrice);
        Assert.Equal(50m, line.ListUnitPrice);
        Assert.Equal(name, line.DiscountName);
        Assert.Equal(80m, order.Total);
        Assert.Equal(20m, order.DiscountTotal);
        Assert.False((await ShopProductAsync(productId)).Price.HasDiscount);
    }

    [Fact]
    public async Task Admin_edits_a_discount_through_the_form_and_the_shop_shows_the_new_price()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, price: 200m);
        var discountId = (await CreateDiscountAsync(DiscountScope.Product, productId, DiscountType.Percentage, 25)).Value;
        var newName = CatalogTestData.Unique("Spring");
        using var admin = await factory.CreateAdminClientAsync();
        var editPath = $"/Admin/Discounts/Edit/{discountId}";
        var form = await admin.GetStringAsync(editPath);

        // What the browser sends back: the form as it was opened, with the name and the value changed.
        var save = await admin.SubmitFormAsync(editPath, new Dictionary<string, string>
        {
            ["Name"] = newName,
            ["Type"] = DiscountType.Percentage.ToString(),
            ["Value"] = "40",
            ["Scope"] = DiscountScope.Product.ToString(),
            ["ProductId"] = productId.ToString(),
            ["StartsAt"] = HttpClientExtensions.InputValue(form, "StartsAt"),
            ["EndsAt"] = "",
            ["ConcurrencyToken"] = HttpClientExtensions.InputValue(form, "ConcurrencyToken"),
        });

        Assert.Equal("/Admin/Discounts", save.Headers.Location?.OriginalString);
        Assert.Contains($"Discount \"{newName}\" was saved.", WebUtility.HtmlDecode(await admin.GetStringAsync("/Admin/Discounts")));
        var product = await ShopProductAsync(productId);
        Assert.Equal(120m, product.Price.FinalPrice);
        Assert.Equal(newName, product.Price.DiscountName);
    }

    [Fact]
    public async Task Admin_switches_a_discount_off_and_on_again_and_the_price_follows()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, price: 100m);
        var discountId = (await CreateDiscountAsync(DiscountScope.Product, productId, DiscountType.FixedAmount, 10m)).Value;
        using var admin = await factory.CreateAdminClientAsync();

        var off = await admin.SubmitFormAsync("/Admin/Discounts", $"/Admin/Discounts/Disable/{discountId}", new Dictionary<string, string>());
        var priceWhenOff = (await ShopProductAsync(productId)).Price.FinalPrice;
        var message = WebUtility.HtmlDecode(await admin.GetStringAsync("/Admin/Discounts"));
        await admin.SubmitFormAsync("/Admin/Discounts", $"/Admin/Discounts/Enable/{discountId}", new Dictionary<string, string>());

        Assert.Equal("/Admin/Discounts", off.Headers.Location?.OriginalString);
        Assert.Equal(100m, priceWhenOff);
        Assert.Contains("The discount is switched off.", message);
        Assert.Equal(90m, (await ShopProductAsync(productId)).Price.FinalPrice);
    }

    [Fact]
    public async Task Admin_deletes_a_discount_after_the_confirmation_page()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, price: 100m);
        var name = CatalogTestData.Unique("Gone");
        var discountId = (await CreateDiscountAsync(DiscountScope.Product, productId, DiscountType.Percentage, 10, name: name)).Value;
        using var admin = await factory.CreateAdminClientAsync();
        var deletePath = $"/Admin/Discounts/Delete/{discountId}";

        var confirmation = WebUtility.HtmlDecode(await admin.GetStringAsync(deletePath));
        var delete = await admin.SubmitFormAsync(deletePath, new Dictionary<string, string>());

        Assert.Contains(name, confirmation);
        Assert.Equal("/Admin/Discounts", delete.Headers.Location?.OriginalString);
        Assert.Contains("The discount was deleted.", await admin.GetStringAsync("/Admin/Discounts"));
        Assert.False((await ShopProductAsync(productId)).Price.HasDiscount);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/Admin/Discounts/Edit/{discountId}")).StatusCode);
    }

    [Fact]
    public async Task A_customer_cannot_reach_the_discount_pages()
    {
        var customer = await factory.RegisterCustomerAsync();

        var response = await customer.Client.GetAsync("/Admin/Discounts");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", response.Headers.Location!.PathAndQuery);
    }
}
