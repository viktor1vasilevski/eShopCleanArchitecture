using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// <see cref="IUnitOfWork.ExecuteInTransactionAsync"/> against real SQL Server (Phase 21): Identity's
/// <c>UserManager</c> saves on its own, yet a failed use case leaves neither its Identity user nor its shop rows behind.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class UnitOfWorkTransactionTests(EShopWebApplicationFactory factory)
{
    [Fact]
    public async Task A_failed_result_rolls_back_the_identity_user_and_the_customer_saved_inside()
    {
        var email = $"rollback-{Guid.NewGuid():N}@test.local";
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();

        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Both are really written to the database (two saves) – and then the use case fails.
            var created = await services.GetRequiredService<IIdentityAccounts>().CreateCustomerUserAsync(email, $"Aa1!{Guid.NewGuid():N}", ct);
            Assert.True(created.IsSuccess);
            services.GetRequiredService<IRepository<Customer>>().Add(Customer.Create(created.Value, "Rolled Back"));
            Assert.True((await unitOfWork.SaveChangesAsync(ct)).IsSuccess);

            return Result.Failure(OrderErrors.HasOpenOrders);
        });

        Assert.Equal(OrderErrors.HasOpenOrders, result.Error);
        // Nothing of it is left – neither in the database (other scopes) nor pending in this context for a later save.
        Assert.Null(await factory.WithServiceAsync<IIdentityAccounts, Application.Responses.Account.AccountUser?>(i => i.FindByEmailAsync(email)));
        Assert.False(await factory.WithServiceAsync<IRepository<Customer>, bool>(c => c.ExistsAsync(x => x.DisplayName.Value == "Rolled Back")));
        Assert.True((await unitOfWork.SaveChangesAsync()).IsSuccess);
        Assert.False(await factory.WithServiceAsync<IRepository<Customer>, bool>(c => c.ExistsAsync(x => x.DisplayName.Value == "Rolled Back")));
    }

    [Fact]
    public async Task A_successful_result_commits_both()
    {
        var email = $"commit-{Guid.NewGuid():N}@test.local";
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var displayName = CatalogTestData.Unique("Committed");

        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var created = await services.GetRequiredService<IIdentityAccounts>().CreateCustomerUserAsync(email, $"Aa1!{Guid.NewGuid():N}", ct);
            services.GetRequiredService<IRepository<Customer>>().Add(Customer.Create(created.Value, displayName));
            return await unitOfWork.SaveChangesAsync(ct);
        });

        Assert.True(result.IsSuccess);
        Assert.NotNull(await factory.WithServiceAsync<IIdentityAccounts, Application.Responses.Account.AccountUser?>(i => i.FindByEmailAsync(email)));
        Assert.True(await factory.WithServiceAsync<IRepository<Customer>, bool>(c => c.ExistsAsync(x => x.DisplayName.Value == displayName)));
    }
}
