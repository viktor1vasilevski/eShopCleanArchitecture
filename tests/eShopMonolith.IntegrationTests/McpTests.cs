using System.Net;
using System.Net.Http.Headers;
using System.Text;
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
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// The remote MCP server (Phase 11) end to end: the SDK's own MCP client talks Streamable HTTP to <c>/mcp</c> of the
/// real app. Covers the door (API key, rate limit, switched off) and that a tool is only another way into the same
/// use cases (validation, <c>Result</c>, outbox).
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class McpTests(EShopWebApplicationFactory factory)
{
    private const string McpPath = "/mcp";

    // ---------------------------------------------------------------- the door: API key

    [Fact]
    public async Task Without_a_key_the_answer_is_401_and_not_a_login_page()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var response = await client.SendAsync(InitializeRequest());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
        // A program is calling: no redirect to /Account/Login and no HTML status page.
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task With_a_wrong_key_the_answer_is_401()
    {
        using var client = factory.CreateClientWithoutRedirects();

        // Same length as the real key, last character different: the hardest case for a comparison.
        var almost = factory.McpApiKey[..^1] + (factory.McpApiKey[^1] == 'a' ? 'b' : 'a');
        var bearer = await client.SendAsync(InitializeRequest(r => r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", almost)));
        var header = await client.SendAsync(InitializeRequest(r => r.Headers.Add("X-Api-Key", "wrong")));

        Assert.Equal(HttpStatusCode.Unauthorized, bearer.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, header.StatusCode);
    }

    [Fact]
    public async Task The_key_is_accepted_as_bearer_token_and_as_x_api_key_header()
    {
        await using var bearer = await ConnectAsync(headers: new() { ["Authorization"] = $"Bearer {factory.McpApiKey}" });
        await using var apiKeyHeader = await ConnectAsync(headers: new() { ["X-Api-Key"] = factory.McpApiKey });

        Assert.NotEmpty(await bearer.ListToolsAsync());
        Assert.NotEmpty(await apiKeyHeader.ListToolsAsync());
    }

    [Fact]
    public async Task The_key_does_not_open_the_admin_pages()
    {
        // The API key scheme belongs to /mcp only; an admin page still wants the sign-in cookie.
        using var client = factory.CreateClientWithoutRedirects();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Admin");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", factory.McpApiKey);
        request.Headers.Add("X-Api-Key", factory.McpApiKey);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task When_the_configured_admin_is_not_an_admin_the_answer_is_401()
    {
        // A valid key must run as a real admin. A customer's e-mail (or a typo) is not enough.
        var customer = await factory.RegisterCustomerAsync();
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("Mcp:AdminUserEmail", customer.Email));
        using var client = host.CreateClient();

        var response = await client.SendAsync(InitializeRequest(Authorize));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(factory.Logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("Mcp:AdminUserEmail", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains(customer.Email, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task An_admin_without_two_factor_sign_in_cannot_be_used_through_MCP()
    {
        // The admin area needs a second factor; the API key must not be a way around it.
        var (email, _, _) = await factory.CreateAdminAsync(withTwoFactor: false);
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("Mcp:AdminUserEmail", email));
        using var client = host.CreateClient();

        var response = await client.SendAsync(InitializeRequest(Authorize));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------------------------------------------------------------- the door: switched off, rate limit

    [Fact]
    public async Task When_the_key_is_not_configured_the_endpoint_does_not_exist()
    {
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("Mcp:ApiKey", ""));
        using var client = host.CreateClient();

        var response = await client.SendAsync(InitializeRequest(Authorize));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        // ...and the shop itself is unaffected.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task A_key_that_is_too_short_keeps_the_endpoint_closed_and_is_reported()
    {
        const string weakKey = "too-short-to-be-a-secret";
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("Mcp:ApiKey", weakKey));
        using var client = host.CreateClient();

        var response = await client.SendAsync(InitializeRequest(r => r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", weakKey)));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains(factory.Logs.Entries, e => e.Level == LogLevel.Critical && e.Message.Contains("Mcp:ApiKey", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains(weakKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Calling_too_fast_is_limited()
    {
        await using var host = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:McpPermitLimit", "2"));
        using var client = host.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            using var response = await client.SendAsync(InitializeRequest(Authorize));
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

        Assert.Equal(17, tools.Count);
        Assert.All(tools, t => Assert.False(string.IsNullOrWhiteSpace(t.Description)));

        var list = tools.Single(t => t.Name == "ListOrders").ProtocolTool;
        Assert.True(list.Annotations!.ReadOnlyHint);
        // Enums travel by name, so the model sees "Placed", "Shipped"... in the schema instead of numbers.
        Assert.Contains("\"Placed\"", list.InputSchema.GetRawText());

        var cancel = tools.Single(t => t.Name == "CancelOrder").ProtocolTool;
        Assert.True(cancel.Annotations!.DestructiveHint);
        Assert.NotEqual(true, cancel.Annotations.ReadOnlyHint);

        Assert.False(tools.Single(t => t.Name == "CreateCategory").ProtocolTool.Annotations!.DestructiveHint);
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
        // Phase 20: the admin in the browser saved the category after Claude read it.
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

        // An empty name is stopped by the same FluentValidation validator as in the admin form.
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
        Assert.Contains("18.00", await visitor.GetStringAsync($"/Products/Details/{productId}"), StringComparison.Ordinal);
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
    public async Task Every_tool_call_is_logged_with_its_outcome_and_the_key_is_never_logged()
    {
        var secretText = CatalogTestData.Unique("Confidential");
        await using var mcp = await ConnectAsync();

        await mcp.CallToolAsync("ListCategories", new Dictionary<string, object?> { ["search"] = secretText });
        await mcp.CallToolAsync("GetOrder", new Dictionary<string, object?> { ["orderId"] = Guid.NewGuid() });

        var entries = factory.Logs.Entries;
        Assert.Contains(entries, e => e.Level == LogLevel.Information && e.Message.StartsWith("MCP tool ListCategories succeeded", StringComparison.Ordinal));
        Assert.Contains(entries, e => e.Level == LogLevel.Warning && e.Message.StartsWith("MCP tool GetOrder returned an error (Order.NotFound)", StringComparison.Ordinal));
        // Neither the key nor what was asked for ends up in a log.
        Assert.DoesNotContain(entries, e => e.Message.Contains(factory.McpApiKey, StringComparison.Ordinal));
        Assert.DoesNotContain(entries, e => e.Message.Contains(secretText, StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>An MCP client (the SDK's) connected to the test server's <c>/mcp</c> – by default with the right key.</summary>
    private async Task<McpClient> ConnectAsync(Dictionary<string, string>? headers = null)
    {
        var http = factory.CreateClient();
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, McpPath),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = headers ?? new() { ["Authorization"] = $"Bearer {factory.McpApiKey}" },
            },
            http,
            loggerFactory: null,
            ownsHttpClient: true);

        return await McpClient.CreateAsync(transport);
    }

    private void Authorize(HttpRequestMessage request) =>
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", factory.McpApiKey);

    /// <summary>The first message of every MCP conversation, as a raw HTTP request (for status code tests).</summary>
    private static HttpRequestMessage InitializeRequest(Action<HttpRequestMessage>? configure = null)
    {
        const string body = """
            {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"tests","version":"1.0"}}}
            """;
        var request = new HttpRequestMessage(HttpMethod.Post, McpPath) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        configure?.Invoke(request);
        return request;
    }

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
