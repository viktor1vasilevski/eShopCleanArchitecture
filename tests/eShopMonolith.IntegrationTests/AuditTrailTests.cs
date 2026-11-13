using System.Net;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// The audit trail: every change through the change tracker gets an entry in the same save – with the actor, the door
/// (browser, MCP, background) and, for the allow-listed properties, the values. Plus the security events Identity saves.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class AuditTrailTests(EShopWebApplicationFactory factory)
{
    [Fact]
    public async Task An_admin_price_change_is_recorded_with_the_admin_the_browser_and_the_values()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, price: 10m, stock: 5);
        using var admin = await factory.CreateAdminClientAsync();
        var adminId = await UserIdOfAsync(factory.AdminEmail);
        var product = await factory.WithServiceAsync<IProductService, Application.Responses.Product.ProductResponse>(
            async s => (await s.GetByIdAsync(productId)).Value);

        var saved = await admin.SubmitFormAsync($"/Admin/Products/Edit/{productId}", new Dictionary<string, string>
        {
            ["Name"] = product.Name,
            ["Description"] = product.Description ?? "",
            ["Price"] = "12",
            ["Stock"] = "5",
            ["CategoryId"] = categoryId.ToString(),
            ["ConcurrencyToken"] = product.ConcurrencyToken,
        });

        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        var entry = Assert.Single(await EntriesAsync(productId), e => e.Action == AuditAction.Modified);
        Assert.Equal(adminId, entry.ActorUserId);
        Assert.Equal(AuditActorKind.Admin, entry.ActorKind);
        Assert.Equal(AuditChannel.Web, entry.Channel);
        Assert.NotNull(entry.TraceId);
        // Name, description and stock were sent again unchanged: only the price is a change.
        var change = Assert.Single(entry.ReadChanges());
        Assert.Equal(("Price", "10.00", "12.00"), (change.Property, change.From, change.To));

        // The admin can read it on the activity page, filtered to this product.
        var page = await admin.GetStringAsync($"/Admin/Activity?entityId={productId}");
        Assert.Contains("12.00", page, StringComparison.Ordinal);
        Assert.Contains(factory.AdminEmail, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Set_up_outside_a_request_is_recorded_as_the_system()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());

        var entry = Assert.Single(await EntriesAsync(productId));

        Assert.Equal(AuditAction.Added, entry.Action);
        Assert.Null(entry.ActorUserId);
        Assert.Equal((AuditActorKind.System, AuditChannel.Background), (entry.ActorKind, entry.Channel));
    }

    [Fact]
    public async Task A_checkout_is_recorded_as_the_customer_and_the_outbox_and_basket_are_not_audited()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), stock: 5);
        var customer = await factory.RegisterCustomerAsync();
        var userId = await UserIdOfAsync(customer.Email);
        await customer.AddToBasketAsync(productId);

        var checkout = await customer.CheckoutAsync();
        var orderId = Guid.Parse(checkout.Headers.Location!.OriginalString.Split('/')[^1]);

        var order = Assert.Single(await EntriesAsync(orderId));
        Assert.Equal(AuditAction.Added, order.Action);
        Assert.Equal((userId, AuditActorKind.Customer, AuditChannel.Web), (order.ActorUserId, order.ActorKind, order.Channel));
        var stock = Assert.Single(await EntriesAsync(productId), e => e.Action == AuditAction.Modified);
        Assert.Equal(("Stock", "5", "4"), Single(stock));

        // The order's e-mail goes out through the outbox; neither it nor the basket leave entries.
        await factory.Emails.WaitForAsync($"We received your order {await OrderNumberAsync(orderId)}");
        var types = await factory.WithServiceAsync<AppDbContext, List<string>>(db => db.Set<AuditEntry>().Select(e => e.EntityType).Distinct().ToListAsync());
        Assert.DoesNotContain(nameof(OutboxMessage), types);
        Assert.DoesNotContain(nameof(Basket), types);
        Assert.DoesNotContain(nameof(BasketItem), types);
    }

    [Fact]
    public async Task A_review_text_change_is_recorded_by_name_without_the_text()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        var customer = await factory.RegisterCustomerAsync();
        await customer.WriteReviewAsync(productId, rating: 4, text: "First words");
        var reviewId = await factory.WithServiceAsync<IRepository<Review>, Guid>(async r => (await r.FindAsync(x => x.ProductId == productId))!.Id);

        await customer.Client.SubmitFormAsync($"/Reviews/Edit/{reviewId}", new Dictionary<string, string>
        {
            ["Rating"] = "4",
            ["Title"] = "",
            ["Text"] = "Second, private words",
        });

        var entry = Assert.Single(await EntriesAsync(reviewId), e => e.Action == AuditAction.Modified);
        var change = Assert.Single(entry.ReadChanges());
        Assert.Equal("Text", change.Property);
        Assert.False(change.HasValues);
        Assert.DoesNotContain("private words", entry.Changes!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_save_leaves_no_entry_not_even_for_a_later_save_of_the_same_context()
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, stock: 5);
        await using var first = factory.Services.CreateAsyncScope();
        await using var second = factory.Services.CreateAsyncScope();
        var firstProduct = (await first.ServiceProvider.GetRequiredService<IRepository<Product>>().GetByIdAsync(productId))!;
        var secondProduct = (await second.ServiceProvider.GetRequiredService<IRepository<Product>>().GetByIdAsync(productId))!;

        firstProduct.SetStock(4);
        Assert.True((await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync()).IsSuccess);
        secondProduct.SetStock(3);
        var secondUnitOfWork = second.ServiceProvider.GetRequiredService<IUnitOfWork>();
        Assert.True((await secondUnitOfWork.SaveChangesAsync()).IsFailure); // the row version changed

        // The failed save's entry is gone from the change tracker, so a later save of the same context cannot write it.
        var secondDb = second.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.DoesNotContain(secondDb.ChangeTracker.Entries<AuditEntry>(), e => e.State == EntityState.Added);
        // Give up the conflicting change (the product and its value objects, which EF tracks as entries of their own).
        foreach (var pending in secondDb.ChangeTracker.Entries().Where(e => e.State != EntityState.Unchanged).ToList())
            pending.State = EntityState.Detached;
        var category = (await second.ServiceProvider.GetRequiredService<IRepository<Category>>().GetByIdAsync(categoryId))!;
        category.Rename(CatalogTestData.Unique("Renamed"));
        Assert.True((await secondUnitOfWork.SaveChangesAsync()).IsSuccess);

        var stockChanges = (await EntriesAsync(productId)).Where(e => e.Action == AuditAction.Modified).ToList();
        Assert.Equal(("Stock", "5", "4"), Single(Assert.Single(stockChanges)));
        Assert.Single(await EntriesAsync(categoryId), e => e.Action == AuditAction.Modified);
    }

    [Fact]
    public async Task Blocking_and_unblocking_are_security_events_of_the_admin()
    {
        var customer = await factory.RegisterCustomerAsync();
        var userId = await UserIdOfAsync(customer.Email);
        var customerId = await CustomerIdOfAsync(userId);
        using var admin = await factory.CreateAdminClientAsync();
        var adminId = await UserIdOfAsync(factory.AdminEmail);

        await admin.SubmitFormAsync($"/Admin/Customers/Details/{userId}", $"/Admin/Customers/Block/{userId}", new Dictionary<string, string>());
        await admin.SubmitFormAsync($"/Admin/Customers/Details/{userId}", $"/Admin/Customers/Unblock/{userId}", new Dictionary<string, string>());

        var events = (await EntriesAsync(customerId)).Where(e => e.Action is AuditAction.CustomerBlocked or AuditAction.CustomerUnblocked).ToList();
        Assert.Equal([AuditAction.CustomerBlocked, AuditAction.CustomerUnblocked], events.Select(e => e.Action));
        Assert.All(events, e => Assert.Equal((adminId, AuditActorKind.Admin, AuditChannel.Web), (e.ActorUserId, e.ActorKind, e.Channel)));
    }

    [Fact]
    public async Task A_password_reset_is_a_security_event_of_the_customer()
    {
        var customer = await factory.RegisterCustomerAsync();
        var userId = await UserIdOfAsync(customer.Email);
        var token = await factory.WithServiceAsync<UserManager<AppUser>, string>(async users =>
            await users.GeneratePasswordResetTokenAsync((await users.FindByIdAsync(userId))!));
        using var anonymous = factory.CreateClientWithoutRedirects();
        var newPassword = $"Bb2@{Guid.NewGuid():N}";

        var reset = await anonymous.SubmitFormAsync("/Account/ResetPassword", new Dictionary<string, string>
        {
            ["UserId"] = userId,
            ["Token"] = token,
            ["NewPassword"] = newPassword,
            ["ConfirmNewPassword"] = newPassword,
        });

        Assert.Equal(HttpStatusCode.Redirect, reset.StatusCode);
        var entry = Assert.Single(await EntriesAsync(await CustomerIdOfAsync(userId)), e => e.Action == AuditAction.PasswordReset);
        Assert.Equal((userId, AuditActorKind.Customer, AuditChannel.Web), (entry.ActorUserId, entry.ActorKind, entry.Channel));
    }

    [Fact]
    public async Task A_deleted_account_keeps_its_entries_without_the_link_to_the_person()
    {
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        var customer = await factory.RegisterCustomerAsync();
        var userId = await UserIdOfAsync(customer.Email);
        var customerId = await CustomerIdOfAsync(userId);
        await customer.WriteReviewAsync(productId);
        var reviewId = await factory.WithServiceAsync<IRepository<Review>, Guid>(async r => (await r.FindAsync(x => x.ProductId == productId))!.Id);

        var delete = await customer.Client.SubmitFormAsync("/Profile/Delete", new Dictionary<string, string> { ["Password"] = customer.Password });

        Assert.Equal(HttpStatusCode.Redirect, delete.StatusCode);
        // The review is gone (database cascade), its "added" entry stays – by a customer, but no longer by whom.
        var review = Assert.Single(await EntriesAsync(reviewId));
        Assert.Equal((null, AuditActorKind.Customer), (review.ActorUserId, review.ActorKind));
        var deleted = Assert.Single(await EntriesAsync(customerId), e => e.Action == AuditAction.AccountDeleted);
        Assert.Equal((null, AuditActorKind.Customer, AuditChannel.Web), (deleted.ActorUserId, deleted.ActorKind, deleted.Channel));
        Assert.Equal(0, await factory.WithServiceAsync<AppDbContext, int>(db => db.Set<AuditEntry>().CountAsync(e => e.ActorUserId == userId)));
    }

    [Fact]
    public async Task Retention_deletes_only_entries_older_than_the_cutoff()
    {
        var now = DateTime.UtcNow;
        var actor = new SystemCurrentUser();
        var old = AuditEntry.Create(AuditAction.Added, "Test", Guid.NewGuid(), [], actor, now.AddDays(-400));
        var recent = AuditEntry.Create(AuditAction.Added, "Test", Guid.NewGuid(), [], actor, now.AddDays(-300));
        await factory.WithServiceAsync<AppDbContext, int>(db =>
        {
            db.AddRange(old, recent);
            return db.SaveChangesAsync();
        });

        await factory.WithServiceAsync<AuditTrailCleanup, int>(c => c.DeleteOlderThanAsync(now.AddDays(-365)));

        Assert.Empty(await EntriesAsync(old.EntityId));
        Assert.Single(await EntriesAsync(recent.EntityId));
    }

    [Fact]
    public async Task The_activity_page_is_for_the_admin_only()
    {
        var customer = await factory.RegisterCustomerAsync();
        using var anonymous = factory.CreateClientWithoutRedirects();

        var asCustomer = await customer.Client.GetAsync("/Admin/Activity");
        var asVisitor = await anonymous.GetAsync("/Admin/Activity");

        Assert.Equal(HttpStatusCode.Redirect, asCustomer.StatusCode);
        Assert.Contains("/Account/AccessDenied", asCustomer.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, asVisitor.StatusCode);
        Assert.Contains("/Account/Login", asVisitor.Headers.Location!.OriginalString, StringComparison.Ordinal);
    }

    private static (string Property, string? From, string? To) Single(AuditEntry entry)
    {
        var change = Assert.Single(entry.ReadChanges());
        return (change.Property, change.From, change.To);
    }

    private Task<List<AuditEntry>> EntriesAsync(Guid entityId) =>
        factory.WithServiceAsync<AppDbContext, List<AuditEntry>>(db =>
            db.Set<AuditEntry>().AsNoTracking().Where(e => e.EntityId == entityId).OrderBy(e => e.OccurredAtUtc).ThenBy(e => e.Id).ToListAsync());

    private Task<string> UserIdOfAsync(string email) =>
        factory.WithServiceAsync<UserManager<AppUser>, string>(async users => (await users.FindByEmailAsync(email))!.Id);

    private Task<Guid> CustomerIdOfAsync(string userId) =>
        factory.WithServiceAsync<AppDbContext, Guid>(db => db.Set<Customer>().Where(c => c.UserId == userId).Select(c => c.Id).SingleAsync());

    private Task<string> OrderNumberAsync(Guid orderId) =>
        factory.WithServiceAsync<AppDbContext, string>(db => db.Set<Order>().Where(o => o.Id == orderId).Select(o => o.Number).SingleAsync());
}
