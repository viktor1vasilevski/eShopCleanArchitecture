using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// The remote MCP server end to end: the SDK's own MCP client talks Streamable HTTP to <c>/mcp</c> of the
/// real app. Covers the door (OAuth token only, rate limit, switched off) and that a tool is only another
/// way into the same use cases (validation, <c>Result</c>, outbox). Every test gets its token the way Claude does
/// (<see cref="McpOAuthFlow"/>); the flow itself is tested in <c>McpOAuthTests</c>.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class McpTests(EShopWebApplicationFactory factory)
{
    // ---------------------------------------------------------------- the door: OAuth token only

    [Fact]
    public async Task Without_a_token_the_answer_is_401_and_not_a_login_page()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var response = await client.SendAsync(McpOAuthFlow.InitializeRequest());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
        // A program is calling: no redirect to /Account/Login and no HTML status page.
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_retired_api_key_or_any_unknown_secret_is_401_with_the_pointer_to_the_sign_in()
    {
        // A client still configured with the old key gets what any caller without a token gets – the
        // pointer to the OAuth metadata, from which it can find the sign-in.
        using var client = factory.CreateClientWithoutRedirects();
        var oldKey = $"{Guid.NewGuid():N}{Guid.NewGuid():N}";

        var bearer = await client.SendAsync(McpOAuthFlow.InitializeRequest(oldKey));
        using var header = McpOAuthFlow.InitializeRequest();
        header.Headers.Add("X-Api-Key", oldKey);
        var apiKeyHeader = await client.SendAsync(header);

        Assert.Equal(HttpStatusCode.Unauthorized, bearer.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, apiKeyHeader.StatusCode);
        Assert.Contains(bearer.Headers.WwwAuthenticate, h => h.Scheme == "Bearer" && h.Parameter!.Contains("resource_metadata", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_token_does_not_open_the_admin_pages()
    {
        // The OAuth scheme belongs to /mcp only; an admin page still wants the sign-in cookie.
        var token = await McpOAuthFlow.AdminAccessTokenAsync(factory, factory);
        using var client = factory.CreateClientWithoutRedirects();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Admin");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
    }

    // ---------------------------------------------------------------- the door: switched off, leftover key, rate limit

    [Fact]
    public async Task When_MCP_is_switched_off_neither_the_endpoint_nor_the_sign_in_for_it_exists()
    {
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("Mcp:Enabled", "false"));
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = EShopWebApplicationFactory.BaseAddress });

        var mcp = await client.SendAsync(McpOAuthFlow.InitializeRequest());
        var metadata = await client.GetAsync("/.well-known/oauth-authorization-server");
        var authorize = await client.GetAsync(McpOAuthFlow.AuthorizeUrl(McpOAuthFlow.Pkce.New().Challenge));

        Assert.Equal(HttpStatusCode.NotFound, mcp.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, metadata.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, authorize.StatusCode);
        // ...and the shop itself is unaffected.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task A_leftover_api_key_in_the_configuration_is_reported_without_its_value_and_opens_nothing()
    {
        // The retired secret Mcp--ApiKey may still be in Key Vault.
        var leftover = $"leftover-{Guid.NewGuid():N}";
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("Mcp:ApiKey", leftover));
        using var client = host.CreateClient();

        var response = await client.SendAsync(McpOAuthFlow.InitializeRequest(leftover));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(factory.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.StartsWith("Mcp:ApiKey is set but no longer used", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains(leftover, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Calling_too_fast_is_limited()
    {
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:McpPermitLimit", "2"));
        var token = await McpOAuthFlow.AdminAccessTokenAsync(host, factory);
        using var client = host.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            using var response = await client.SendAsync(McpOAuthFlow.InitializeRequest(token));
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
    }

    // ---------------------------------------------------------------- tools

    [Fact]
    public async Task The_tool_list_describes_every_tool_and_marks_what_it_may_do()
    {
        await using var mcp = await ConnectAsync();

        var tools = await mcp.ListToolsAsync();

        Assert.Equal(20, tools.Count);
        Assert.All(tools, t => Assert.False(string.IsNullOrWhiteSpace(t.Description)));

        var list = tools.Single(t => t.Name == "ListOrders").ProtocolTool;
        Assert.True(list.Annotations!.ReadOnlyHint);
        // Enums travel by name, so the model sees "Placed", "Shipped"... in the schema instead of numbers.
        Assert.Contains("\"Placed\"", list.InputSchema.GetRawText());

        var cancel = tools.Single(t => t.Name == "CancelOrder").ProtocolTool;
        Assert.True(cancel.Annotations!.DestructiveHint);
        Assert.NotEqual(true, cancel.Annotations.ReadOnlyHint);

        Assert.False(tools.Single(t => t.Name == "CreateCategory").ProtocolTool.Annotations!.DestructiveHint);

        // Twice is 40, not 20: a client must not repeat it by itself.
        Assert.False(tools.Single(t => t.Name == "AddStock").ProtocolTool.Annotations!.IdempotentHint);

        // The only tool that reaches beyond the shop: it downloads from the internet.
        Assert.Equal(["SetProductImage"], tools.Where(t => t.ProtocolTool.Annotations!.OpenWorldHint == true).Select(t => t.Name));
    }

    [Fact]
    public async Task ListCategories_returns_the_categories_of_the_shop()
    {
        var name = CatalogTestData.Unique("Soaps");
        var categoryId = await factory.CreateCategoryAsync(name);
        await factory.CreateProductAsync(categoryId);
        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync("ListCategories", new Dictionary<string, object?> { ["search"] = name });

        Assert.NotEqual(true, result.IsError);
        using var json = JsonDocument.Parse(TextOf(result));
        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(categoryId, item.GetProperty("id").GetGuid());
        Assert.Equal(name, item.GetProperty("name").GetString());
        Assert.Equal(1, item.GetProperty("productCount").GetInt32());
    }

    [Fact]
    public async Task GetCategory_then_UpdateCategory_renames_the_category()
    {
        var categoryId = await factory.CreateCategoryAsync(CatalogTestData.Unique("Beard Oild"));
        var newName = CatalogTestData.Unique("Beard Oils");
        await using var mcp = await ConnectAsync();
        var read = await ReadCategoryAsync(mcp, categoryId);

        var result = await mcp.CallToolAsync("UpdateCategory", new Dictionary<string, object?>
        {
            ["categoryId"] = categoryId,
            ["name"] = newName,
            ["concurrencyToken"] = read.GetProperty("concurrencyToken").GetString(),
        });

        Assert.NotEqual(true, result.IsError);
        var saved = await factory.WithServiceAsync<ICategoryService, CategoryResponse>(async s => (await s.GetByIdAsync(categoryId)).Value);
        Assert.Equal(newName, saved.Name);
    }

    [Fact]
    public async Task UpdateCategory_with_a_stale_token_is_refused_instead_of_overwriting()
    {
        // The admin in the browser saved the category after Claude read it.
        var categoryId = await factory.CreateCategoryAsync(CatalogTestData.Unique("Soaps"));
        await using var mcp = await ConnectAsync();
        var read = await ReadCategoryAsync(mcp, categoryId);
        var browserName = CatalogTestData.Unique("Soaps by the admin");
        await factory.WithServiceAsync<ICategoryService, Application.Responses.Shared.Result>(s =>
            s.UpdateAsync(categoryId, new UpdateCategoryRequest(browserName, null, read.GetProperty("concurrencyToken").GetString()!)));

        var result = await mcp.CallToolAsync("UpdateCategory", new Dictionary<string, object?>
        {
            ["categoryId"] = categoryId,
            ["name"] = CatalogTestData.Unique("Soaps by Claude"),
            ["concurrencyToken"] = read.GetProperty("concurrencyToken").GetString(),
        });

        Assert.True(result.IsError);
        Assert.Contains("Common.ConcurrencyConflict", TextOf(result), StringComparison.Ordinal);
        var saved = await factory.WithServiceAsync<ICategoryService, CategoryResponse>(async s => (await s.GetByIdAsync(categoryId)).Value);
        Assert.Equal(browserName, saved.Name);
    }

    [Fact]
    public async Task A_validation_failure_is_a_clear_tool_error_and_changes_nothing()
    {
        var originalName = CatalogTestData.Unique("Candles");
        var categoryId = await factory.CreateCategoryAsync(originalName);
        await using var mcp = await ConnectAsync();

        // An empty name is stopped by the use case itself, as in the admin form.
        var result = await mcp.CallToolAsync("UpdateCategory", new Dictionary<string, object?>
        {
            ["categoryId"] = categoryId,
            ["name"] = "",
            ["concurrencyToken"] = (await ReadCategoryAsync(mcp, categoryId)).GetProperty("concurrencyToken").GetString(),
        });

        Assert.True(result.IsError);
        var text = TextOf(result);
        Assert.StartsWith("Validation failed", text, StringComparison.Ordinal);
        Assert.Contains("Name", text, StringComparison.Ordinal);
        var saved = await factory.WithServiceAsync<ICategoryService, CategoryResponse>(async s => (await s.GetByIdAsync(categoryId)).Value);
        Assert.Equal(originalName, saved.Name);
    }

    [Fact]
    public async Task A_failed_result_is_a_tool_error_with_the_error_code()
    {
        await using var mcp = await ConnectAsync();

        // An order that does not exist: the use case returns OrderErrors.NotFound, the tool passes it on.
        var result = await mcp.CallToolAsync("CancelOrder", new Dictionary<string, object?> { ["orderId"] = Guid.NewGuid() });

        Assert.True(result.IsError);
        Assert.Contains("Order.NotFound", TextOf(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateProduct_with_a_stale_token_is_refused_instead_of_overwriting()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), price: 10m, stock: 5);
        await using var mcp = await ConnectAsync();
        var read = await ReadProductAsync(mcp, productId);

        // First update with the token that was read: fine. The same token again is now stale.
        var first = await mcp.CallToolAsync("UpdateProduct", UpdateArguments(read, price: 12m));
        var second = await mcp.CallToolAsync("UpdateProduct", UpdateArguments(read, price: 99m));

        Assert.NotEqual(true, first.IsError);
        Assert.True(second.IsError);
        Assert.Contains("Common.ConcurrencyConflict", TextOf(second), StringComparison.Ordinal);
        var saved = await factory.WithServiceAsync<IProductService, ProductResponse>(async s => (await s.GetByIdAsync(productId)).Value);
        Assert.Equal(12m, saved.Price);
    }

    [Fact]
    public async Task A_change_through_MCP_is_recorded_as_the_admin_through_Claude()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), price: 10m, stock: 5);
        await using var mcp = await ConnectAsync();
        var read = await ReadProductAsync(mcp, productId);

        await mcp.CallToolAsync("UpdateProduct", UpdateArguments(read, price: 14m));

        var entry = await factory.WithServiceAsync<AppDbContext, AuditEntry>(db =>
            db.Set<AuditEntry>().SingleAsync(e => e.EntityId == productId && e.Action == AuditAction.Modified));
        var adminId = await factory.WithServiceAsync<UserManager<AppUser>, string>(async users => (await users.FindByEmailAsync(factory.AdminEmail))!.Id);
        Assert.Equal((adminId, AuditActorKind.Admin, AuditChannel.Mcp), (entry.ActorUserId, entry.ActorKind, entry.Channel));
        var change = Assert.Single(entry.ReadChanges());
        Assert.Equal(("Price", "10.00", "14.00"), (change.Property, change.From, change.To));
    }

    [Fact]
    public async Task AddStock_adds_without_a_token_and_is_recorded_as_the_admin_through_Claude()
    {
        var name = CatalogTestData.Unique("Mug");
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), name, stock: 5);
        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync("AddStock", new Dictionary<string, object?> { ["productId"] = productId, ["quantity"] = 20 });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal($"Added 20 to \"{name}\". 25 in stock now.", TextOf(result));
        var entry = await factory.WithServiceAsync<AppDbContext, AuditEntry>(db =>
            db.Set<AuditEntry>().SingleAsync(e => e.EntityId == productId && e.Action == AuditAction.Modified));
        Assert.Equal((AuditActorKind.Admin, AuditChannel.Mcp), (entry.ActorKind, entry.Channel));
        var change = Assert.Single(entry.ReadChanges());
        Assert.Equal(("Stock", "5", "25"), (change.Property, change.From, change.To));
    }

    [Fact]
    public async Task CreateDiscount_on_a_category_lowers_the_price_customers_see()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, price: 20m);
        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync("CreateDiscount", new Dictionary<string, object?>
        {
            ["name"] = CatalogTestData.Unique("Sale"),
            ["type"] = "Percentage",
            ["value"] = 10,
            ["scope"] = "Category",
            ["targetId"] = categoryId,
            ["startsAt"] = DateTimeOffset.UtcNow.AddMinutes(-5).ToString("O"),
        });

        Assert.NotEqual(true, result.IsError);
        using var visitor = factory.CreateClient();
        Assert.Contains("$18.00", await visitor.GetStringAsync($"/Products/Details/{productId}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancelOrder_goes_through_the_use_case_stock_comes_back_and_the_email_is_in_the_outbox()
    {
        var (orderId, number, productId) = await PlaceOrderAsync(stock: 5, quantity: 2);
        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync("CancelOrder", new Dictionary<string, object?> { ["orderId"] = orderId });

        Assert.NotEqual(true, result.IsError);
        var order = await factory.WithServiceAsync<IOrderAdminService, OrderDetailsResponse>(async s => (await s.GetAsync(orderId)).Value);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        var product = await factory.WithServiceAsync<IProductService, ProductResponse>(async s => (await s.GetByIdAsync(productId)).Value);
        Assert.Equal(5, product.Stock);

        // The outbox message was written in the same save as the new status...
        var payloads = await factory.WithServiceAsync<IRepository<OutboxMessage>, IReadOnlyList<string>>(r =>
            r.GetAsync(m => m.Payload, filter: m => m.Type == OrderEventMessage.MessageType));
        Assert.Contains(payloads.Select(OrderEventMessage.Deserialize), m => m.OrderId == orderId && m.Type == OrderEventType.Cancelled);
        // ...and the background service sends it, as for a cancel from the admin page.
        await factory.Emails.WaitForAsync($"Your order {number} was cancelled");
    }

    [Fact]
    public async Task ListOrders_filters_by_date_range_with_an_exclusive_end()
    {
        var (orderId, number, _) = await PlaceOrderAsync();
        var placedAt = await factory.WithServiceAsync<IOrderAdminService, DateTime>(async s => (await s.GetAsync(orderId)).Value.PlacedAtUtc);
        var placed = new DateTimeOffset(DateTime.SpecifyKind(placedAt, DateTimeKind.Utc));
        await using var mcp = await ConnectAsync();

        // [placed, placed + 1 h) contains the order; [placed - 1 h, placed) does not: the end is exclusive.
        // An offset other than UTC in the arguments checks the conversion as well.
        var skopje = TimeSpan.FromHours(1);
        var inside = await CountOrdersAsync(mcp, number, placed.ToOffset(skopje), placed.AddHours(1).ToOffset(skopje));
        var before = await CountOrdersAsync(mcp, number, placed.AddHours(-1).ToOffset(skopje), placed.ToOffset(skopje));

        Assert.Equal(1, inside);
        Assert.Equal(0, before);
    }

    // ---------------------------------------------------------------- logging

    [Fact]
    public async Task Every_tool_call_is_logged_with_its_outcome_and_nothing_secret_is_logged()
    {
        var secretText = CatalogTestData.Unique("Confidential");
        await using var mcp = await ConnectAsync();

        await mcp.CallToolAsync("ListCategories", new Dictionary<string, object?> { ["search"] = secretText });
        await mcp.CallToolAsync("GetOrder", new Dictionary<string, object?> { ["orderId"] = Guid.NewGuid() });

        var entries = factory.Logs.Entries;
        Assert.Contains(entries, e => e.Level == LogLevel.Information && e.Message.StartsWith("MCP tool ListCategories succeeded", StringComparison.Ordinal));
        Assert.Contains(entries, e => e.Level == LogLevel.Warning && e.Message.StartsWith("MCP tool GetOrder returned an error (Order.NotFound)", StringComparison.Ordinal));
        // What was asked for never ends up in a log (the tokens: McpOAuthTests).
        Assert.DoesNotContain(entries, e => e.Message.Contains(secretText, StringComparison.Ordinal));
        // No scheme treats a token as an API key, so no OAuth call logs a false warning.
        Assert.DoesNotContain(entries, e => e.Message.Contains("API key is invalid", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>An MCP client (the SDK's) on the test server's <c>/mcp</c>, with a token of the seeded admin.</summary>
    // ---------------------------------------------------------------- customers and reviews

    [Fact]
    public async Task ListCustomers_finds_a_customer_by_email_with_their_order_count()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId);
        await customer.CheckoutAsync();
        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync("ListCustomers", new Dictionary<string, object?> { ["search"] = customer.Email });

        Assert.NotEqual(true, result.IsError);
        using var json = JsonDocument.Parse(TextOf(result));
        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(customer.Email, item.GetProperty("email").GetString());
        Assert.Equal(customer.DisplayName, item.GetProperty("displayName").GetString());
        Assert.Equal(1, item.GetProperty("orderCount").GetInt32());
        Assert.False(item.GetProperty("isBlocked").GetBoolean());
    }

    [Fact]
    public async Task ListPendingReviews_then_ApproveReview_publishes_the_review_in_the_shop()
    {
        var (productId, customer) = await PendingReviewAsync("Lovely smell, lasts all day");
        await using var mcp = await ConnectAsync();

        var review = await ReadPendingReviewAsync(mcp, customer.DisplayName);
        var result = await mcp.CallToolAsync("ApproveReview", new Dictionary<string, object?>
        {
            ["reviewId"] = review.GetProperty("id").GetGuid(),
            ["concurrencyToken"] = review.GetProperty("concurrencyToken").GetString(),
        });

        Assert.Equal("Lovely smell, lasts all day", review.GetProperty("text").GetString());
        Assert.NotEqual(true, result.IsError);
        using var visitor = factory.CreateClientWithoutRedirects();
        Assert.Contains("Lovely smell, lasts all day", await visitor.GetStringAsync($"/Products/Details/{productId}"));
    }

    [Fact]
    public async Task RejectReview_keeps_the_review_out_of_the_shop_and_its_author_sees_the_reason()
    {
        var (productId, customer) = await PendingReviewAsync("Buy cheaper at another shop");
        await using var mcp = await ConnectAsync();
        var review = await ReadPendingReviewAsync(mcp, customer.DisplayName);

        var result = await mcp.CallToolAsync("RejectReview", new Dictionary<string, object?>
        {
            ["reviewId"] = review.GetProperty("id").GetGuid(),
            ["concurrencyToken"] = review.GetProperty("concurrencyToken").GetString(),
            ["reason"] = "Please review the product itself",
        });

        Assert.NotEqual(true, result.IsError);
        Assert.Contains("Please review the product itself", await customer.Client.GetStringAsync("/Profile/Reviews"));
        using var visitor = factory.CreateClientWithoutRedirects();
        Assert.DoesNotContain("Buy cheaper at another shop", await visitor.GetStringAsync($"/Products/Details/{productId}"));
    }

    [Fact]
    public async Task ApproveReview_with_a_stale_token_is_refused_and_the_review_stays_rejected()
    {
        // The admin rejected the review in the browser after Claude listed it.
        var (_, customer) = await PendingReviewAsync("Meh");
        await using var mcp = await ConnectAsync();
        var review = await ReadPendingReviewAsync(mcp, customer.DisplayName);
        var reviewId = review.GetProperty("id").GetGuid();
        var token = review.GetProperty("concurrencyToken").GetString()!;
        await factory.WithServiceAsync<IReviewModerationService, Application.Responses.Shared.Result>(s =>
            s.RejectAsync(reviewId, new Application.Requests.Review.RejectReviewRequest(null, token)));

        var result = await mcp.CallToolAsync("ApproveReview", new Dictionary<string, object?>
        {
            ["reviewId"] = reviewId,
            ["concurrencyToken"] = token,
        });

        Assert.True(result.IsError);
        Assert.Contains("Common.ConcurrencyConflict", TextOf(result), StringComparison.Ordinal);
        var pending = await mcp.CallToolAsync("ListPendingReviews", new Dictionary<string, object?> { ["search"] = customer.DisplayName });
        using var json = JsonDocument.Parse(TextOf(pending));
        Assert.Empty(json.RootElement.GetProperty("items").EnumerateArray());
    }

    private async Task<(Guid ProductId, TestCustomer Author)> PendingReviewAsync(string text)
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        var customer = await factory.RegisterCustomerAsync();
        Assert.Equal(HttpStatusCode.Redirect, (await customer.WriteReviewAsync(productId, text: text)).StatusCode);
        return (productId, customer);
    }

    private static async Task<JsonElement> ReadPendingReviewAsync(McpClient mcp, string authorName)
    {
        var result = await mcp.CallToolAsync("ListPendingReviews", new Dictionary<string, object?> { ["search"] = authorName });
        Assert.NotEqual(true, result.IsError);
        using var json = JsonDocument.Parse(TextOf(result));
        return Assert.Single(json.RootElement.GetProperty("items").EnumerateArray()).Clone();
    }

    // ---------------------------------------------------------------- product images

    [Fact]
    public async Task SetProductImage_downloads_the_picture_and_the_shop_serves_its_own_copy()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        var url = FakeImageHost.UniqueUrl();
        var picture = FakeImageHost.Jpeg();
        factory.ImageHost.Serve(url, picture);
        await using var mcp = await ConnectAsync();
        var read = await ReadProductAsync(mcp, productId);

        var result = await mcp.CallToolAsync("SetProductImage", ImageArguments(read, url));

        Assert.Equal(JsonValueKind.Null, read.GetProperty("imageUrl").ValueKind);
        Assert.NotEqual(true, result.IsError);
        using var json = JsonDocument.Parse(TextOf(result));
        var imageId = json.RootElement.GetProperty("imageId").GetGuid();
        var imageUrl = json.RootElement.GetProperty("imageUrl").GetString()!;
        Assert.Equal($"https://localhost/images/products/{productId}/{imageId}", imageUrl);
        using var visitor = factory.CreateClientWithoutRedirects();
        Assert.Equal(picture, await visitor.GetByteArrayAsync(imageUrl));
    }

    [Fact]
    public async Task SetProductImage_replaces_the_picture_and_deletes_the_old_file()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        var (first, second) = (FakeImageHost.UniqueUrl(), FakeImageHost.UniqueUrl());
        factory.ImageHost.Serve(first, FakeImageHost.Jpeg());
        factory.ImageHost.Serve(second, FakeImageHost.Jpeg(4096));
        await using var mcp = await ConnectAsync();
        var firstResult = await mcp.CallToolAsync("SetProductImage", ImageArguments(await ReadProductAsync(mcp, productId), first));
        var oldImageId = JsonDocument.Parse(TextOf(firstResult)).RootElement.GetProperty("imageId").GetGuid();

        var result = await mcp.CallToolAsync("SetProductImage", ImageArguments(await ReadProductAsync(mcp, productId), second));

        Assert.NotEqual(true, result.IsError);
        Assert.NotEqual(oldImageId, JsonDocument.Parse(TextOf(result)).RootElement.GetProperty("imageId").GetGuid());
        Assert.Null(await OpenBlobAsync(productId, oldImageId));
        using var visitor = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/images/products/{productId}/{oldImageId}")).StatusCode);
    }

    [Fact]
    public async Task SetProductImage_with_a_stale_token_is_refused_and_the_product_keeps_no_picture()
    {
        // The admin saved the product in the browser after Claude read it.
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        var url = FakeImageHost.UniqueUrl();
        factory.ImageHost.Serve(url, FakeImageHost.Jpeg());
        await using var mcp = await ConnectAsync();
        var read = await ReadProductAsync(mcp, productId);
        await mcp.CallToolAsync("UpdateProduct", UpdateArguments(read, price: 77m));

        var result = await mcp.CallToolAsync("SetProductImage", ImageArguments(read, url));

        Assert.True(result.IsError);
        Assert.Contains("Common.ConcurrencyConflict", TextOf(result), StringComparison.Ordinal);
        Assert.Null((await factory.WithServiceAsync<IProductService, ProductResponse>(async s => (await s.GetByIdAsync(productId)).Value)).ImageId);
    }

    [Theory]
    [InlineData("https://example.com/candle.jpg", "ProductImage.UrlNotAllowed")]
    [InlineData("http://loremflickr.com/800/600/candle", "ProductImage.UrlNotAllowed")]
    public async Task SetProductImage_refuses_a_url_off_the_allowlist_without_fetching_it(string url, string code)
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync("SetProductImage", ImageArguments(await ReadProductAsync(mcp, productId), url));

        Assert.True(result.IsError);
        Assert.Contains(code, TextOf(result), StringComparison.Ordinal);
        Assert.DoesNotContain(factory.ImageHost.Requests, r => r.AbsoluteUri == new Uri(url).AbsoluteUri);
    }

    [Fact]
    public async Task SetProductImage_refuses_a_download_that_is_not_a_picture()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        var url = FakeImageHost.UniqueUrl();
        // A server may say "image/jpeg" about anything: the bytes decide.
        factory.ImageHost.Serve(url, "<html><body>Not found</body></html>"u8.ToArray(), contentType: "image/jpeg");
        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync("SetProductImage", ImageArguments(await ReadProductAsync(mcp, productId), url));

        Assert.True(result.IsError);
        Assert.Contains("ProductImage.FormatNotSupported", TextOf(result), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, (await ReadProductAsync(mcp, productId)).GetProperty("imageUrl").ValueKind);
    }

    [Fact]
    public async Task RemoveProductImage_clears_the_picture_and_deletes_the_file()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        var url = FakeImageHost.UniqueUrl();
        factory.ImageHost.Serve(url, FakeImageHost.Jpeg());
        await using var mcp = await ConnectAsync();
        var set = await mcp.CallToolAsync("SetProductImage", ImageArguments(await ReadProductAsync(mcp, productId), url));
        var withPicture = JsonDocument.Parse(TextOf(set)).RootElement;
        var imageId = withPicture.GetProperty("imageId").GetGuid();

        var result = await mcp.CallToolAsync("RemoveProductImage", new Dictionary<string, object?>
        {
            ["productId"] = productId,
            ["concurrencyToken"] = withPicture.GetProperty("concurrencyToken").GetString(),
        });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(TextOf(result)).RootElement.GetProperty("imageUrl").ValueKind);
        Assert.Null(await OpenBlobAsync(productId, imageId));
    }

    [Fact]
    public async Task ListProducts_shows_the_picture_address_so_claude_can_skip_products_that_have_one()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var withPicture = await factory.CreateProductAsync(categoryId);
        var without = await factory.CreateProductAsync(categoryId);
        var url = FakeImageHost.UniqueUrl();
        factory.ImageHost.Serve(url, FakeImageHost.Jpeg());
        await using var mcp = await ConnectAsync();
        await mcp.CallToolAsync("SetProductImage", ImageArguments(await ReadProductAsync(mcp, withPicture), url));

        var result = await mcp.CallToolAsync("ListProducts", new Dictionary<string, object?> { ["categoryId"] = categoryId });

        using var json = JsonDocument.Parse(TextOf(result));
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("id").GetGuid());
        Assert.StartsWith($"https://localhost/images/products/{withPicture}/", items[withPicture].GetProperty("imageUrl").GetString());
        Assert.Equal(JsonValueKind.Null, items[without].GetProperty("imageUrl").ValueKind);
    }

    [Fact]
    public async Task A_read_only_connection_cannot_set_a_picture_and_nothing_is_downloaded()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        var url = FakeImageHost.UniqueUrl();
        factory.ImageHost.Serve(url, FakeImageHost.Jpeg());
        await using var mcp = await McpOAuthFlow.ConnectAdminAsync(factory, factory, allowChanges: false);

        var result = await mcp.CallToolAsync("SetProductImage", ImageArguments(await ReadProductAsync(mcp, productId), url));

        Assert.True(result.IsError);
        Assert.Contains("Mcp.ScopeMissing", TextOf(result), StringComparison.Ordinal);
        Assert.DoesNotContain(factory.ImageHost.Requests, r => r.AbsoluteUri == url);
    }

    private static Dictionary<string, object?> ImageArguments(JsonElement product, string imageUrl) => new()
    {
        ["productId"] = product.GetProperty("id").GetGuid(),
        ["imageUrl"] = imageUrl,
        ["concurrencyToken"] = product.GetProperty("concurrencyToken").GetString(),
    };

    /// <summary>The file in Blob Storage (Azurite), or <c>null</c> once it is deleted. Downloads in the tests are JPEGs.</summary>
    private async Task<object?> OpenBlobAsync(Guid productId, Guid imageId)
    {
        var file = await factory.WithServiceAsync<IProductImageStorage, Application.Responses.Product.ProductImageContent?>(s =>
            s.OpenReadAsync($"products/{productId}/{imageId}.jpg"));
        if (file is not null)
            await file.Content.DisposeAsync();
        return file;
    }

    private Task<McpClient> ConnectAsync() => McpOAuthFlow.ConnectAdminAsync(factory, factory);

    private static string TextOf(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    private static async Task<JsonElement> ReadCategoryAsync(McpClient mcp, Guid categoryId)
    {
        var result = await mcp.CallToolAsync("GetCategory", new Dictionary<string, object?> { ["categoryId"] = categoryId });
        Assert.NotEqual(true, result.IsError);
        return JsonSerializer.Deserialize<JsonElement>(TextOf(result));
    }

    private static async Task<JsonElement> ReadProductAsync(McpClient mcp, Guid productId)
    {
        var result = await mcp.CallToolAsync("GetProduct", new Dictionary<string, object?> { ["productId"] = productId });
        Assert.NotEqual(true, result.IsError);
        return JsonSerializer.Deserialize<JsonElement>(TextOf(result));
    }

    private static Dictionary<string, object?> UpdateArguments(JsonElement product, decimal price) => new()
    {
        ["productId"] = product.GetProperty("id").GetGuid(),
        ["name"] = product.GetProperty("name").GetString(),
        ["description"] = product.GetProperty("description").GetString(),
        ["price"] = price,
        ["stock"] = product.GetProperty("stock").GetInt32(),
        ["categoryId"] = product.GetProperty("categoryId").GetGuid(),
        ["concurrencyToken"] = product.GetProperty("concurrencyToken").GetString(),
    };

    private static async Task<int> CountOrdersAsync(McpClient mcp, string number, DateTimeOffset from, DateTimeOffset to)
    {
        var result = await mcp.CallToolAsync("ListOrders", new Dictionary<string, object?>
        {
            ["search"] = number,
            ["placedFrom"] = from.ToString("O"),
            ["placedTo"] = to.ToString("O"),
            ["pageSize"] = 1,
        });
        Assert.NotEqual(true, result.IsError);
        using var json = JsonDocument.Parse(TextOf(result));
        return json.RootElement.GetProperty("totalCount").GetInt32();
    }

    private async Task<(Guid OrderId, string Number, Guid ProductId)> PlaceOrderAsync(int stock = 5, int quantity = 1)
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), price: 25m, stock: stock);
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId, quantity);
        var checkout = await customer.CheckoutAsync();
        var orderId = Guid.Parse(checkout.Headers.Location!.OriginalString["/Orders/Details/".Length..]);
        var order = await factory.WithServiceAsync<IOrderAdminService, OrderDetailsResponse>(async s => (await s.GetAsync(orderId)).Value);
        return (orderId, order.Number, productId);
    }
}
