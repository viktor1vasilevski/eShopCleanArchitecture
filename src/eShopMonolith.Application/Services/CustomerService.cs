using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations;
using eShopMonolith.Domain.Entities;
using FluentValidation;

namespace eShopMonolith.Application.Services;

internal sealed class CustomerService(
    IRepository<Customer> customers,
    IUnitOfWork unitOfWork,
    IValidator<ChangeDisplayNameRequest> validator) : ICustomerService
{
    public async Task<Result> ChangeDisplayNameAsync(string userId, ChangeDisplayNameRequest request, CancellationToken cancellationToken = default)
    {
        if (await validator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        var customer = await customers.FindAsync(c => c.UserId == userId, cancellationToken);
        if (customer is null)
            return Result.Failure(AccountErrors.NotACustomer);

        var renamed = DomainResult.Try(() => customer.Rename(request.DisplayName));
        if (renamed.IsFailure)
            return renamed;

        // One row changes; every review reads the name through the navigation.
        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
