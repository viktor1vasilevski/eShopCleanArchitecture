using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Domain.Tests.Entities;

public sealed class CategoryTests
{
    [Fact]
    public void Create_sets_name_and_description()
    {
        var category = Category.Create(" Lamps ", " Lights for every room ");

        Assert.Equal("Lamps", category.Name.Value);
        Assert.Equal("Lights for every room", category.Description);
        Assert.Empty(category.Products);
    }

    [Fact]
    public void Blank_description_is_stored_as_null()
    {
        var category = Category.Create("Lamps", "   ");

        Assert.Null(category.Description);
    }

    [Fact]
    public void Too_long_description_is_rejected()
    {
        var exception = Assert.Throws<DomainException>(
            () => Category.Create("Lamps", new string('a', Category.DescriptionMaxLength + 1)));

        Assert.Equal(DomainErrorCodes.CategoryDescriptionTooLong, exception.Code);
    }

    [Fact]
    public void Rename_replaces_the_name()
    {
        var category = Category.Create("Lamps", null);

        category.Rename("Lighting");

        Assert.Equal("Lighting", category.Name.Value);
    }
}
