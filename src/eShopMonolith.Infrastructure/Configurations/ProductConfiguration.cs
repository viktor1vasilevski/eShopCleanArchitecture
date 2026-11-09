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
        builder.ToTable("Products");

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

        builder.Property(p => p.Description).HasMaxLength(Product.DescriptionMaxLength);
        builder.Property(p => p.IsActive).IsRequired();
        builder.HasIndex(p => p.IsActive);

        // Computed; not a column.
        builder.Ignore(p => p.IsInStock);

        // The relationship itself (FK, Restrict) is configured in CategoryConfiguration.

        // SQL Server rowversion: changes on every update. Two admins editing the same product
        // at once -> the second save fails instead of silently overwriting the first.
        builder.Property<byte[]>(RowVersion).IsRowVersion();
    }
}
