using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.Entities;

public sealed class CustomerTests
{
    [Fact]
    public void Create_needs_a_user_and_normalises_the_name()
    {
        var customer = Customer.Create("user-1", "  Ana   Petrova ");

        Assert.Equal("user-1", customer.UserId);
        Assert.Equal("Ana Petrova", customer.DisplayName.Value);
        Assert.Equal(DomainErrorCodes.CustomerUserRequired, Assert.Throws<DomainException>(() => Customer.Create(" ", "Ana")).Code);
    }

    [Theory]
    [InlineData("", DomainErrorCodes.DisplayNameRequired)]
    [InlineData("A", DomainErrorCodes.DisplayNameTooShort)]
    public void Invalid_display_names_are_rejected(string name, string expectedCode)
    {
        Assert.Equal(expectedCode, Assert.Throws<DomainException>(() => Customer.Create("user-1", name)).Code);
    }

    [Fact]
    public void Too_long_display_name_is_rejected()
    {
        var exception = Assert.Throws<DomainException>(() => DisplayName.Create(new string('a', DisplayName.MaxLength + 1)));

        Assert.Equal(DomainErrorCodes.DisplayNameTooLong, exception.Code);
    }

    [Fact]
    public void Rename_replaces_the_display_name()
    {
        var customer = Customer.Create("user-1", "Ana");

        customer.Rename("Ana P.");

        Assert.Equal("Ana P.", customer.DisplayName.Value);
    }
}
