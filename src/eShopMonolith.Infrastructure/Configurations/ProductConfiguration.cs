using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    /// <summary>Shadow property: the domain does not need it, only persistence does.</summary>
    public const string RowVersion = "RowVersion";

    public void Configure(EntityTypeBuilder<Product> builder)
    {
        // The value objects already guarantee these; the database keeps them true even for hand-written SQL.
        builder.ToTable("Products", table =>
        {
            table.HasCheckConstraint("CK_Products_Stock", "[Stock] >= 0");
            table.HasCheckConstraint("CK_Products_Price", "[Price] > 0");
        });

        // Value objects as owned types: plain columns of the Products table.
        builder.OwnsOne(p => p.Name, name =>
        {
            name.Property(n => n.Value).HasColumnName("Name").HasMaxLength(ProductName.MaxLength).IsRequired();
            name.HasIndex(n => n.Value);
        });
        builder.Navigation(p => p.Name).IsRequired();

        builder.OwnsOne(p => p.Price, price =>
        {
            price.Property(v => v.Value).HasColumnName("Price").HasPrecision(18, UnitPrice.DecimalPlaces).IsRequired();
        });
        builder.Navigation(p => p.Price).IsRequired();

        builder.OwnsOne(p => p.Stock, stock =>
        {
            stock.Property(v => v.Value).HasColumnName("Stock").IsRequired();
        });
        builder.Navigation(p => p.Stock).IsRequired();

        // Optional value object: all four columns are NULL when the product has no image.
        // ImageId and SizeInBytes are not nullable in the class, so EF Core can tell "no image" from "image".
        builder.OwnsOne(p => p.Image, image =>
        {
            image.Property(i => i.ImageId).HasColumnName("ImageId");
            image.Property(i => i.BlobName).HasColumnName("ImageBlobName")
                .HasMaxLength(ProductImage.BlobNameMaxLength).IsUnicode(false).IsRequired();
            image.Property(i => i.ContentType).HasColumnName("ImageContentType")
                .HasMaxLength(ProductImage.ContentTypeMaxLength).IsUnicode(false).IsRequired();
            image.Property(i => i.SizeInBytes).HasColumnName("ImageSizeInBytes");
        });

        builder.Property(p => p.Description).HasMaxLength(Product.DescriptionMaxLength);
        builder.Property(p => p.IsActive).IsRequired();
        builder.HasIndex(p => p.IsActive);

        // Computed; not columns.
        builder.Ignore(p => p.IsInStock);
        builder.Ignore(p => p.HasImage);

        // The relationships themselves are configured in CategoryConfiguration and ReviewConfiguration.
        // The read-only Reviews collection is backed by the private _reviews list.
        builder.Navigation(p => p.Reviews).UsePropertyAccessMode(PropertyAccessMode.Field);

        // SQL Server rowversion: changes on every update. Two admins editing the same product
        // at once -> the second save fails instead of silently overwriting the first.
        builder.Property<byte[]>(RowVersion).IsRowVersion();
    }
}
