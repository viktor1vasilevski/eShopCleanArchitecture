using System.Net;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

[Collection(WebAppCollection.Name)]
public sealed class OrderingTests(EShopWebApplicationFactory factory)
{
    private static readonly CheckoutRequest Address = new("Racer", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000", PaymentMethod.OnDelivery);

    private async Task<Guid> NewProductAsync(int stock = 5, decimal price = 10m) =>
        await factory.CreateProductAsync(await factory.CreateCategoryAsync(), price: price, stock: stock);

    private async Task<int> StockOfAsync(Guid productId) =>
        (await factory.WithServiceAsync<IProductService, Result<ProductResponse>>(s => s.GetByIdAsync(productId))).Value.Stock;

    private Task<OrderDetailsResponse> OrderAsync(Guid orderId) =>
        factory.WithServiceAsync<IOrderAdminService, OrderDetailsResponse>(async s => (await s.GetAsync(orderId)).Value);

    private static Guid OrderIdFrom(HttpResponseMessage checkout)
    {
        Assert.Equal(HttpStatusCode.Redirect, checkout.StatusCode);
        var location = checkout.Headers.Location!.OriginalString;
        Assert.StartsWith("/Orders/Details/", location);
        return Guid.Parse(location["/Orders/Details/".Length..]);
    }

    private async Task<(TestCustomer Customer, Guid OrderId)> PlaceOrderAsync(Guid productId, int quantity = 1)
    {
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId, quantity);
        return (customer, OrderIdFrom(await customer.CheckoutAsync()));
    }

    [Fact]
    public async Task A_second_product_can_be_added_to_an_existing_basket_and_bought()
    {
        // Regression: the second line of an existing basket was taken for an existing
        // row (domain-generated id) and the save failed as "changed by someone else". Every earlier test used one
        // product per basket.
        var first = await NewProductAsync(price: 10m);
        var second = await NewProductAsync(price: 20m);
        var customer = await factory.RegisterCustomerAsync();

        var addFirst = await customer.AddToBasketAsync(first);
        var addSecond = await customer.AddToBasketAsync(second);

        // Success redirects to the basket; a failure goes back to the product page with an error message.
        Assert.Equal("/Basket", addFirst.Headers.Location?.OriginalString);
        Assert.Equal("/Basket", addSecond.Headers.Location?.OriginalString);

        var order = await OrderAsync(OrderIdFrom(await customer.CheckoutAsync()));
        Assert.Equal(2, order.Lines.Count);
        Assert.Equal(30m, order.Total);
    }

    [Fact]
    public async Task The_basket_shows_its_lines_in_the_order_they_were_added()
    {
        // The basket orders its lines by Id in SQL. With version 7 GUIDs that was a random order (SQL Server compares
        // the random end of a GUID first); SequentialGuid makes it the order of adding. Five lines: a random order
        // matches by chance only once in 120 runs.
        var categoryId = await factory.CreateCategoryAsync();
        var names = Enumerable.Range(1, 5).Select(i => CatalogTestData.Unique($"Line {i}")).ToList();
        var customer = await factory.RegisterCustomerAsync();
        foreach (var name in names)
            await customer.AddToBasketAsync(await factory.CreateProductAsync(categoryId, name));

        var page = WebUtility.HtmlDecode(await customer.Client.GetStringAsync("/Basket"));

        var positions = names.Select(name => page.IndexOf(name, StringComparison.Ordinal)).ToList();
        Assert.All(positions, position => Assert.True(position >= 0));
        Assert.Equal(positions.Order().ToList(), positions);
    }

    [Fact]
    public async Task Checkout_takes_the_stock_empties_the_basket_and_shows_the_order()
    {
        var productId = await NewProductAsync(stock: 5, price: 12.50m);
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId, 2);

        var orderId = OrderIdFrom(await customer.CheckoutAsync());

        Assert.Equal(3, await StockOfAsync(productId));
        var order = await OrderAsync(orderId);
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(25m, order.Total);
        Assert.Matches(@"^\d{4}-\d{6}$", order.Number);
        Assert.Equal(0, await factory.WithServiceAsync<IBasketService, int>(s => s.GetItemCountAsync(order.CustomerUserId!)));
        Assert.Contains(order.Number, await customer.Client.GetStringAsync("/Orders"));
    }

    [Fact]
    public async Task Two_customers_racing_for_the_last_unit_only_one_wins()
    {
        var productId = await NewProductAsync(stock: 1);
        var first = await factory.RegisterCustomerAsync();
        var second = await factory.RegisterCustomerAsync();
        await first.AddToBasketAsync(productId);
        await second.AddToBasketAsync(productId);
        var userIds = await Task.WhenAll(
            factory.WithServiceAsync<IAccountService, string>(async _ => await UserIdOfAsync(first.Email)),
            factory.WithServiceAsync<IAccountService, string>(async _ => await UserIdOfAsync(second.Email)));

        // Each checkout in its own scope (its own DbContext), at the same time.
        var results = await Task.WhenAll(userIds.Select(userId =>
            factory.WithServiceAsync<ICheckoutService, Result<Guid>>(s => s.PlaceOrderAsync(userId, Address))));

        Assert.Single(results, r => r.IsSuccess);
        var loser = Assert.Single(results, r => r.IsFailure);
        // Whatever the timing, the loser reads the stock only after the winner's lock is gone: a clear
        // "out of stock", never "changed by someone else, try again".
        Assert.Equal("Basket.CannotPlace", loser.Error.Code);
        Assert.Equal(0, await StockOfAsync(productId));
    }

    [Fact]
    public async Task Another_save_of_a_product_waits_for_the_checkouts_lock_instead_of_failing_the_checkout()
    {
        // Regression: without the row lock an admin's rename between the checkout's read and its save made the checkout
        // fail on the row version, although the stock was enough. Deterministic, without sleeping: the test sees the admin's save waiting
        // for the checkout's session in sys.dm_exec_requests. Without the lock the admin's save goes straight through,
        // "waited" stays false and the checkout's save fails – the test fails either way.
        var productId = await NewProductAsync(stock: 5);
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId, 2);
        var userId = await UserIdOfAsync(customer.Email);

        await using var checkout = factory.Services.CreateAsyncScope();
        var unitOfWork = checkout.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var db = checkout.ServiceProvider.GetRequiredService<AppDbContext>();
        Task<Result>? adminSave = null;
        var waited = false;

        var checkoutSave = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var basket = await checkout.ServiceProvider.GetRequiredService<IBasketRepository>().GetForCheckoutAsync(userId, ct);
            var sessionId = await db.Database.SqlQuery<short>($"SELECT @@SPID AS [Value]").SingleAsync(ct);

            adminSave = Task.Run(() => RenameAsync(productId));
            waited = await WaitUntilBlockedByAsync(sessionId, adminSave);

            basket!.Items[0].Product.DecreaseStock(2);
            return await unitOfWork.SaveChangesAsync(ct);
        });

        Assert.True(waited);
        Assert.True(checkoutSave.IsSuccess);
        // The admin read the product before the checkout committed, so the admin's version is the outdated one now.
        Assert.Equal(CommonErrors.ConcurrencyConflict, (await adminSave!).Error);
        Assert.Equal(3, await StockOfAsync(productId));
    }

    [Fact]
    public async Task Adding_stock_waits_for_a_checkout_and_adds_to_what_it_leaves()
    {
        // Deterministic like the test above. Without the lock the addition reads the old stock and fails on the row version.
        var productId = await NewProductAsync(stock: 5);
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId, 2);
        var userId = await UserIdOfAsync(customer.Email);

        await using var checkout = factory.Services.CreateAsyncScope();
        var unitOfWork = checkout.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var db = checkout.ServiceProvider.GetRequiredService<AppDbContext>();
        Task<Result<StockAddedResponse>>? adding = null;
        var waited = false;

        var checkoutSave = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var basket = await checkout.ServiceProvider.GetRequiredService<IBasketRepository>().GetForCheckoutAsync(userId, ct);
            var sessionId = await db.Database.SqlQuery<short>($"SELECT @@SPID AS [Value]").SingleAsync(ct);

            adding = Task.Run(() => factory.WithServiceAsync<IProductService, Result<StockAddedResponse>>(
                s => s.AddStockAsync(productId, new AddStockRequest(20))));
            waited = await WaitUntilBlockedByAsync(sessionId, adding);

            basket!.Items[0].Product.DecreaseStock(2);
            return await unitOfWork.SaveChangesAsync(ct);
        });

        Assert.True(waited);
        Assert.True(checkoutSave.IsSuccess);
        Assert.Equal(23, (await adding!).Value.Stock);
        Assert.Equal(23, await StockOfAsync(productId));
    }

    [Fact]
    public async Task A_lock_outside_a_transaction_is_refused()
    {
        // It would end with its own statement and protect nothing.
        var customer = await factory.RegisterCustomerAsync();
        var userId = await UserIdOfAsync(customer.Email);

        await using var scope = factory.Services.CreateAsyncScope();
        var baskets = scope.ServiceProvider.GetRequiredService<IBasketRepository>();
        var orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        var usages = scope.ServiceProvider.GetRequiredService<IAssistantUsageRepository>();
        var products = scope.ServiceProvider.GetRequiredService<IProductRepository>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => baskets.GetForCheckoutAsync(userId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => orders.GetForCancelAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => usages.GetForCountingAsync(Guid.NewGuid(), new DateOnly(2026, 12, 22)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => products.GetForStockChangeAsync(Guid.NewGuid()));
    }

    // Another person's change of the product, in its own scope (its own DbContext and connection).
    private async Task<Result> RenameAsync(Guid productId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var product = await scope.ServiceProvider.GetRequiredService<IRepository<Product>>().GetByIdAsync(productId);
        product!.UpdateDetails(CatalogTestData.Unique("Renamed"), null);
        return await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
    }

    // True as soon as another session waits for a lock of this one; false if `other` finished without waiting.
    private async Task<bool> WaitUntilBlockedByAsync(short sessionId, Task other)
    {
        await using var connection = new SqlConnection(factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM sys.dm_exec_requests WHERE blocking_session_id = @session", connection);
        command.Parameters.AddWithValue("@session", sessionId);

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if ((int)(await command.ExecuteScalarAsync())! > 0)
                return true;
            if (other.IsCompleted)
                return false;

            await Task.Delay(20);
        }

        return false;
    }

    [Fact]
    public async Task Two_stock_changes_from_the_same_version_only_the_first_is_saved()
    {
        // The guarantee behind "only one buyer gets the last unit", without depending on timing: both contexts read
        // the same row version, both take stock, both save. Only the owned Stock value changes; EF Core still checks
        // the product's RowVersion, because the owned value lives in the same row (measured: the test also passes
        // without AuditInterceptor's owned-value rule, and fails without the row version).
        var productId = await NewProductAsync(stock: 5);

        await using var first = factory.Services.CreateAsyncScope();
        await using var second = factory.Services.CreateAsyncScope();
        var firstProduct = await first.ServiceProvider.GetRequiredService<IRepository<Product>>().GetByIdAsync(productId);
        var secondProduct = await second.ServiceProvider.GetRequiredService<IRepository<Product>>().GetByIdAsync(productId);

        firstProduct!.DecreaseStock(2);
        secondProduct!.DecreaseStock(3);
        var firstSave = await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        var secondSave = await second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();

        Assert.True(firstSave.IsSuccess);
        Assert.Equal(CommonErrors.ConcurrencyConflict, secondSave.Error);
        Assert.Equal(3, await StockOfAsync(productId));
    }

    [Fact]
    public async Task A_customer_with_three_orders_waiting_to_be_shipped_cannot_order_a_fourth()
    {
        var productId = await NewProductAsync(stock: 10);
        var customer = await factory.RegisterCustomerAsync();
        for (var i = 0; i < Order.MaxPlacedOrdersPerCustomer; i++)
        {
            await customer.AddToBasketAsync(productId);
            OrderIdFrom(await customer.CheckoutAsync());
        }

        await customer.AddToBasketAsync(productId);
        var refused = await customer.CheckoutAsync();

        // The checkout page again, with the reason; the stock is untouched by the refused order.
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Contains("orders waiting to be paid or shipped", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(10 - Order.MaxPlacedOrdersPerCustomer, await StockOfAsync(productId));
    }

    [Fact]
    public async Task Cancelling_gives_the_stock_back()
    {
        var productId = await NewProductAsync(stock: 4);
        var (customer, orderId) = await PlaceOrderAsync(productId, quantity: 3);
        Assert.Equal(1, await StockOfAsync(productId));

        var cancel = await customer.Client.SubmitFormAsync($"/Orders/Details/{orderId}", $"/Orders/Cancel/{orderId}", new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.Redirect, cancel.StatusCode);
        Assert.Equal(OrderStatus.Cancelled, (await OrderAsync(orderId)).Status);
        Assert.Equal(4, await StockOfAsync(productId));
    }

    [Fact]
    public async Task A_hidden_product_blocks_checkout()
    {
        var productId = await NewProductAsync();
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId);
        await factory.WithServiceAsync<IProductService, Result>(s => s.SetActiveAsync(productId, isActive: false));

        var checkout = await customer.CheckoutAsync();

        Assert.Equal(HttpStatusCode.Redirect, checkout.StatusCode);
        Assert.Equal("/Basket", checkout.Headers.Location!.OriginalString);
        Assert.Equal(5, await StockOfAsync(productId));
    }

    [Fact]
    public async Task A_customer_cannot_see_or_cancel_another_customers_order()
    {
        var productId = await NewProductAsync();
        var (_, orderId) = await PlaceOrderAsync(productId);
        var other = await factory.RegisterCustomerAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"/Orders/Details/{orderId}")).StatusCode);
        var cancel = await other.Client.SubmitFormAsync("/Orders", $"/Orders/Cancel/{orderId}", new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.NotFound, cancel.StatusCode);
        Assert.Equal(OrderStatus.Placed, (await OrderAsync(orderId)).Status);
    }

    [Fact]
    public async Task Admin_ships_and_delivers_and_a_shipped_order_cannot_be_cancelled()
    {
        var productId = await NewProductAsync();
        var (_, orderId) = await PlaceOrderAsync(productId);
        using var admin = await factory.CreateAdminClientAsync();

        await admin.SubmitFormAsync($"/Admin/Orders/Details/{orderId}", $"/Admin/Orders/Ship/{orderId}", new Dictionary<string, string>());
        var cancel = await factory.WithServiceAsync<IOrderAdminService, Result>(s => s.CancelAsync(orderId));
        await admin.SubmitFormAsync($"/Admin/Orders/Details/{orderId}", $"/Admin/Orders/Deliver/{orderId}", new Dictionary<string, string>());

        Assert.Equal("Order.InvalidTransition", cancel.Error.Code);
        Assert.Equal(OrderStatus.Delivered, (await OrderAsync(orderId)).Status);
        Assert.Equal(4, await StockOfAsync(productId));
    }

    [Fact]
    public async Task Admin_sees_the_customer_with_orders_and_can_block_them()
    {
        var productId = await NewProductAsync();
        var (customer, _) = await PlaceOrderAsync(productId);
        var userId = await UserIdOfAsync(customer.Email);
        using var admin = await factory.CreateAdminClientAsync();

        var details = await admin.GetStringAsync($"/Admin/Customers/Details/{userId}");
        Assert.Contains(customer.Email, details);
        var list = await admin.GetStringAsync($"/Admin/Customers?search={Uri.EscapeDataString(customer.Email)}");
        Assert.Contains(customer.DisplayName, list);

        var block = await admin.SubmitFormAsync($"/Admin/Customers/Details/{userId}", $"/Admin/Customers/Block/{userId}", new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.Redirect, block.StatusCode);

        using var again = factory.CreateClientWithoutRedirects();
        var login = await again.LoginAsync(customer.Email, customer.Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains("temporarily locked", await login.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Account_deletion_waits_for_open_orders_and_then_anonymises_them()
    {
        var productId = await NewProductAsync();
        var (customer, orderId) = await PlaceOrderAsync(productId);

        var refused = await customer.Client.SubmitFormAsync("/Profile/Delete", new Dictionary<string, string> { ["Password"] = customer.Password });
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Contains("orders that are not delivered yet", await refused.Content.ReadAsStringAsync());

        await factory.WithServiceAsync<IOrderAdminService, Result>(s => s.CancelAsync(orderId));
        var deleted = await customer.Client.SubmitFormAsync("/Profile/Delete", new Dictionary<string, string> { ["Password"] = customer.Password });

        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        var order = await OrderAsync(orderId);
        Assert.Null(order.CustomerUserId);
        Assert.Equal("Deleted customer", order.DeliveryAddress.FullName);
        Assert.Single(order.Lines); // the shop keeps its bookkeeping
    }

    [Fact]
    public async Task The_customer_changes_a_quantity_in_the_basket_and_the_order_takes_it()
    {
        var productId = await NewProductAsync(stock: 10, price: 10m);
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId, 2);

        var update = await UpdateQuantityAsync(customer, productId, 5);

        Assert.Equal("/Basket", update.Headers.Location?.OriginalString);
        Assert.Matches($"""id="qty-{productId}"[^>]*value="5" """.TrimEnd(), await customer.Client.GetStringAsync("/Basket"));
        var order = await OrderAsync(OrderIdFrom(await customer.CheckoutAsync()));
        Assert.Equal(5, Assert.Single(order.Lines).Quantity);
        Assert.Equal(50m, order.Total);
    }

    [Fact]
    public async Task A_quantity_above_the_stock_is_refused_with_a_message_and_the_basket_keeps_the_old_one()
    {
        var productId = await NewProductAsync(stock: 3);
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(productId, 1);

        var update = await UpdateQuantityAsync(customer, productId, 7);

        Assert.Equal("/Basket", update.Headers.Location?.OriginalString);
        var page = WebUtility.HtmlDecode(await customer.Client.GetStringAsync("/Basket"));
        Assert.Contains("Only 3 of", page);
        Assert.Matches($"""id="qty-{productId}"[^>]*value="1" """.TrimEnd(), page);
    }

    [Fact]
    public async Task The_customer_removes_a_line_and_only_the_other_one_is_ordered()
    {
        var kept = await NewProductAsync(price: 10m);
        var removed = await NewProductAsync(price: 20m);
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(kept);
        await customer.AddToBasketAsync(removed);

        var remove = await customer.Client.SubmitFormAsync("/Basket", "/Basket/Remove", new Dictionary<string, string>
        {
            ["productId"] = removed.ToString(),
        });

        Assert.Equal("/Basket", remove.Headers.Location?.OriginalString);
        Assert.DoesNotContain($"qty-{removed}", await customer.Client.GetStringAsync("/Basket"));
        var order = await OrderAsync(OrderIdFrom(await customer.CheckoutAsync()));
        Assert.Equal(kept, Assert.Single(order.Lines).ProductId);
    }

    [Fact]
    public async Task Admin_finds_a_new_order_in_the_list_and_cancels_it_the_stock_comes_back()
    {
        var productId = await NewProductAsync(stock: 5);
        var (_, orderId) = await PlaceOrderAsync(productId, quantity: 2);
        var number = (await OrderAsync(orderId)).Number;
        using var admin = await factory.CreateAdminClientAsync();

        var list = await admin.GetStringAsync($"/Admin/Orders?status={OrderStatus.Placed}&search={number}");
        var cancel = await admin.SubmitFormAsync($"/Admin/Orders/Details/{orderId}", $"/Admin/Orders/Cancel/{orderId}", new Dictionary<string, string>());

        Assert.Contains(number, list);
        Assert.Contains($"/Admin/Orders/Details/{orderId}", list);
        Assert.Equal($"/Admin/Orders/Details/{orderId}", cancel.Headers.Location?.OriginalString);
        Assert.Contains("The order was cancelled and its stock given back.", await admin.GetStringAsync($"/Admin/Orders/Details/{orderId}"));
        Assert.Equal(OrderStatus.Cancelled, (await OrderAsync(orderId)).Status);
        Assert.Equal(5, await StockOfAsync(productId));
    }

    [Fact]
    public async Task Admin_cancelling_a_shipped_order_gets_the_reason_and_nothing_changes()
    {
        var productId = await NewProductAsync(stock: 5);
        var (_, orderId) = await PlaceOrderAsync(productId);
        await factory.WithServiceAsync<IOrderAdminService, Result>(s => s.ShipAsync(orderId));
        using var admin = await factory.CreateAdminClientAsync();

        await admin.SubmitFormAsync($"/Admin/Orders/Details/{orderId}", $"/Admin/Orders/Cancel/{orderId}", new Dictionary<string, string>());

        Assert.Contains("Only an order that has not been shipped can be cancelled.", await admin.GetStringAsync($"/Admin/Orders/Details/{orderId}"));
        Assert.Equal(OrderStatus.Shipped, (await OrderAsync(orderId)).Status);
        Assert.Equal(4, await StockOfAsync(productId));
    }

    private static Task<HttpResponseMessage> UpdateQuantityAsync(TestCustomer customer, Guid productId, int quantity) =>
        customer.Client.SubmitFormAsync("/Basket", "/Basket/Update", new Dictionary<string, string>
        {
            ["productId"] = productId.ToString(),
            ["quantity"] = quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });

    private Task<string> UserIdOfAsync(string email) =>
        factory.WithServiceAsync<Microsoft.AspNetCore.Identity.UserManager<eShopMonolith.Infrastructure.Identity.AppUser>, string>(
            async users => (await users.FindByEmailAsync(email))!.Id);
}
