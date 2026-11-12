using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.ValueObjects;

public sealed class ProductImageOnProductTests
{
    private static Product NewProduct() => Product.Create("Lamp", null, 10m, 1, Category.Create("Lamps", null));

    [Fact]
    public void A_new_product_has_no_image()
    {
        Assert.False(NewProduct().HasImage);
    }

    [Fact]
    public void Set_image_returns_the_previous_one()
    {
        var product = NewProduct();
        var first = ProductImage.Create(product.Id, ProductImage.Png, 10);
        var second = ProductImage.Create(product.Id, ProductImage.Jpeg, 10);

        Assert.Null(product.SetImage(first));
        Assert.Same(first, product.SetImage(second));
        Assert.Same(second, product.Image);
    }

    [Fact]
    public void Remove_image_returns_the_removed_one()
    {
        var product = NewProduct();
        var image = ProductImage.Create(product.Id, ProductImage.Png, 10);
        product.SetImage(image);

        Assert.Same(image, product.RemoveImage());
        Assert.False(product.HasImage);
        Assert.Null(product.RemoveImage());
    }
}
