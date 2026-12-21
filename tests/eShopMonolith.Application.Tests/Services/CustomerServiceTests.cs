using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Application.Validations.Account;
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

        var result = await new CustomerService(customers, unitOfWork, new ChangeDisplayNameRequestValidator()).ChangeDisplayNameAsync("user-ana", new ChangeDisplayNameRequest("Ana P."));

        Assert.True(result.IsSuccess);
        Assert.Equal("Ana P.", ana.DisplayName.Value);
        Assert.Equal(1, unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_user_without_a_customer_cannot_rename()
    {
        var result = await new CustomerService(new FakeRepository<Customer>(), new FakeUnitOfWork(), new ChangeDisplayNameRequestValidator())
            .ChangeDisplayNameAsync("admin-user", new ChangeDisplayNameRequest("Admin"));

        Assert.Equal(AccountErrors.NotACustomer, result.Error);
    }

    [Fact]
    public async Task A_name_that_breaks_the_rules_is_refused_before_anything_is_loaded()
    {
        var unitOfWork = new FakeUnitOfWork();

        var result = await new CustomerService(new FakeRepository<Customer>(), unitOfWork, new ChangeDisplayNameRequestValidator())
            .ChangeDisplayNameAsync("user-ana", new ChangeDisplayNameRequest(" "));

        TestValidation.AssertInvalid(result, nameof(ChangeDisplayNameRequest.DisplayName));
        Assert.Equal(0, unitOfWork.SaveCount);
    }
}
