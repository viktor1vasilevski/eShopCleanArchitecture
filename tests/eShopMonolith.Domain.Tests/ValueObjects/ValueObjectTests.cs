using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.ValueObjects;

public sealed class NameTests
{
    [Fact]
    public void Names_are_trimmed()
    {
        Assert.Equal("Lamps", CategoryName.Create("  Lamps ").Value);
        Assert.Equal("Desk lamp", ProductName.Create(" Desk lamp ").Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_names_are_rejected(string? name)
    {
        Assert.Equal(DomainErrorCodes.CategoryNameRequired, Assert.Throws<DomainException>(() => CategoryName.Create(name)).Code);
        Assert.Equal(DomainErrorCodes.ProductNameRequired, Assert.Throws<DomainException>(() => ProductName.Create(name)).Code);
    }

    [Fact]
    public void Names_longer_than_the_limit_are_rejected()
    {
        Assert.Equal(DomainErrorCodes.CategoryNameTooLong,
            Assert.Throws<DomainException>(() => CategoryName.Create(new string('a', CategoryName.MaxLength + 1))).Code);
        Assert.Equal(DomainErrorCodes.ProductNameTooLong,
            Assert.Throws<DomainException>(() => ProductName.Create(new string('a', ProductName.MaxLength + 1))).Code);
    }

    [Fact]
    public void Value_objects_with_the_same_value_are_equal()
    {
        Assert.Equal(CategoryName.Create("Lamps"), CategoryName.Create("Lamps"));
        Assert.True(UnitPrice.Create(9.99m) == UnitPrice.Create(9.99m));
        Assert.NotEqual(StockQuantity.Create(1), StockQuantity.Create(2));
    }
}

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
