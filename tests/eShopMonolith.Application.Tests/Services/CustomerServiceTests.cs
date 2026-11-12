using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Services;

public sealed class CustomerServiceTests
{
    [Fact]
    public async Task Rename_changes_the_one_stored_name()
    {
        var customers = new FakeRepository<Customer>();
        var ana = Customer.Create("user-ana", "Ana");
        customers.Items.Add(ana);
        var unitOfWork = new FakeUnitOfWork();

        var result = await new CustomerService(customers, unitOfWork).ChangeDisplayNameAsync("user-ana", new ChangeDisplayNameRequest("Ana P."));

        Assert.True(result.IsSuccess);
        Assert.Equal("Ana P.", ana.DisplayName.Value);
        Assert.Equal(1, unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_user_without_a_customer_cannot_rename()
    {
        var result = await new CustomerService(new FakeRepository<Customer>(), new FakeUnitOfWork())
            .ChangeDisplayNameAsync("admin-user", new ChangeDisplayNameRequest("Admin"));

        Assert.Equal(AccountErrors.NotACustomer, result.Error);
    }
}
