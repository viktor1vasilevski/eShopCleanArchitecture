using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.ValueObjects;

public sealed class UnitPriceTests
{
    [Theory]
    [InlineData(0.01)]
    [InlineData(999.99)]
    [InlineData(1_000_000)]
    public void Valid_prices_are_accepted(decimal price)
    {
        Assert.Equal(price, UnitPrice.Create(price).Value);
    }

    [Theory]
    [InlineData(0, DomainErrorCodes.PriceNotPositive)]
    [InlineData(-1, DomainErrorCodes.PriceNotPositive)]
    [InlineData(1_000_000.01, DomainErrorCodes.PriceTooHigh)]
    [InlineData(9.999, DomainErrorCodes.PriceTooManyDecimals)]
    public void Invalid_prices_are_rejected(decimal price, string expectedCode)
    {
        var exception = Assert.Throws<DomainException>(() => UnitPrice.Create(price));

        Assert.Equal(expectedCode, exception.Code);
    }
}
