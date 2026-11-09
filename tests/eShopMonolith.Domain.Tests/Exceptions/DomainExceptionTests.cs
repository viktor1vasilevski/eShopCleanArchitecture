using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Domain.Tests.Exceptions;

public sealed class DomainExceptionTests
{
    [Fact]
    public void Carries_its_code_and_message()
    {
        var exception = new DomainException("Product.InsufficientStock", "Not enough stock.");

        Assert.Equal("Product.InsufficientStock", exception.Code);
        Assert.Equal("Not enough stock.", exception.Message);
    }
}
