using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Helpers;

public sealed class ProductSearchTextTests
{
    private static readonly Func<Product, ProductSearchSource> Source = ProductSearchText.Source.Compile();

    [Fact]
    public void Name_category_and_description_make_the_text()
    {
        var product = Product.Create("Wool jacket", "Keeps you warm.", 80m, 2, Category.Create("Clothing", null));

        var source = Source(product);

        Assert.Equal(product.Id, source.ProductId);
        Assert.Equal("Wool jacket. Category: Clothing. Keeps you warm.", source.Text);
    }

    [Fact]
    public void Without_a_description_the_text_ends_after_the_category()
    {
        var product = Product.Create("Wool jacket", null, 80m, 2, Category.Create("Clothing", null));

        Assert.Equal("Wool jacket. Category: Clothing.", Source(product).Text);
    }

    [Fact]
    public void Price_and_stock_are_not_part_of_the_meaning()
    {
        var category = Category.Create("Clothing", null);

        Assert.Equal(
            Source(Product.Create("Wool jacket", null, 80m, 2, category)).Text,
            Source(Product.Create("Wool jacket", null, 95m, 0, category)).Text);
    }
}
