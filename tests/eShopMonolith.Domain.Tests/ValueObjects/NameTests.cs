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
