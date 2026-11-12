using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.ValueObjects;

public sealed class StockQuantityTests
{
    [Fact]
    public void Negative_stock_is_rejected()
    {
        Assert.Equal(DomainErrorCodes.StockNegative, Assert.Throws<DomainException>(() => StockQuantity.Create(-1)).Code);
    }

    [Fact]
    public void Add_and_subtract_return_new_values()
    {
        var stock = StockQuantity.Create(5);

        Assert.Equal(8, stock.Add(3).Value);
        Assert.Equal(2, stock.Subtract(3).Value);
        Assert.Equal(5, stock.Value); // immutable
    }

    [Fact]
    public void Subtracting_more_than_available_is_rejected()
    {
        var exception = Assert.Throws<DomainException>(() => StockQuantity.Create(2).Subtract(3));

        Assert.Equal(DomainErrorCodes.StockInsufficient, exception.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Quantities_to_add_or_subtract_must_be_positive(int quantity)
    {
        var stock = StockQuantity.Create(5);

        Assert.Equal(DomainErrorCodes.StockQuantityNotPositive, Assert.Throws<DomainException>(() => stock.Add(quantity)).Code);
        Assert.Equal(DomainErrorCodes.StockQuantityNotPositive, Assert.Throws<DomainException>(() => stock.Subtract(quantity)).Code);
    }

    [Fact]
    public void Adding_beyond_the_int_range_is_rejected()
    {
        var exception = Assert.Throws<DomainException>(() => StockQuantity.Create(int.MaxValue).Add(1));

        Assert.Equal(DomainErrorCodes.StockTooLarge, exception.Code);
    }
}
