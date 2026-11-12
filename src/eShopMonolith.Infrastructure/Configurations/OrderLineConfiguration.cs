using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> builder)
    {
        // Same rules as Quantity and UnitPrice, kept by the database as well.
        builder.ToTable("OrderLines", table =>
        {
            table.HasCheckConstraint("CK_OrderLines_Quantity", "[Quantity] BETWEEN 1 AND 99");
            table.HasCheckConstraint("CK_OrderLines_UnitPrice", "[UnitPrice] > 0 AND [ListUnitPrice] > 0");
        });

        // A real foreign key to the product, plus a snapshot of its name and price (what was bought and paid).
        builder.HasOne(l => l.Product)
            .WithMany()
            .HasForeignKey(l => l.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(l => l.ProductName).HasMaxLength(ProductName.MaxLength).IsRequired();

        builder.OwnsOne(l => l.UnitPrice, price =>
            price.Property(p => p.Value).HasColumnName("UnitPrice").HasPrecision(18, UnitPrice.DecimalPlaces).IsRequired());
        builder.Navigation(l => l.UnitPrice).IsRequired();

        builder.OwnsOne(l => l.ListUnitPrice, price =>
            price.Property(p => p.Value).HasColumnName("ListUnitPrice").HasPrecision(18, UnitPrice.DecimalPlaces).IsRequired());
        builder.Navigation(l => l.ListUnitPrice).IsRequired();

        builder.Property(l => l.DiscountName).HasMaxLength(DiscountName.MaxLength);

        builder.OwnsOne(l => l.Quantity, quantity => quantity.Property(q => q.Value).HasColumnName("Quantity").IsRequired());
        builder.Navigation(l => l.Quantity).IsRequired();

        builder.Ignore(l => l.LineTotal);
        builder.Ignore(l => l.ListLineTotal);
    }
}
