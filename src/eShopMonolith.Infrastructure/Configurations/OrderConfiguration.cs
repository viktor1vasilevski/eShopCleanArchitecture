using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    /// <summary>Shadow property: only persistence needs it.</summary>
    public const string RowVersion = "RowVersion";

    /// <summary>The SQL sequence behind the readable order numbers.</summary>
    public const string NumberSequence = "OrderNumbers";

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");

        builder.Property(o => o.Number).HasMaxLength(Order.NumberMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(o => o.Number).IsUnique();

        // A real navigation to the customer. SET NULL: an order outlives a deleted account (it is anonymised first).
        builder.HasOne(o => o.Customer)
            .WithMany(c => c.Orders)
            .HasForeignKey(o => o.CustomerId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.OwnsOne(o => o.DeliveryAddress, address =>
        {
            address.Property(a => a.FullName).HasColumnName("DeliveryFullName").HasMaxLength(DeliveryAddress.FullNameMaxLength).IsRequired();
            address.Property(a => a.Street).HasColumnName("DeliveryStreet").HasMaxLength(DeliveryAddress.StreetMaxLength).IsRequired();
            address.Property(a => a.City).HasColumnName("DeliveryCity").HasMaxLength(DeliveryAddress.CityMaxLength).IsRequired();
            address.Property(a => a.PostalCode).HasColumnName("DeliveryPostalCode").HasMaxLength(DeliveryAddress.PostalCodeMaxLength).IsRequired();
            address.Property(a => a.Country).HasColumnName("DeliveryCountry").HasMaxLength(DeliveryAddress.CountryMaxLength).IsRequired();
            address.Property(a => a.Phone).HasColumnName("DeliveryPhone").HasMaxLength(DeliveryAddress.PhoneMaxLength).IsRequired();
        });
        builder.Navigation(o => o.DeliveryAddress).IsRequired();

        builder.Property(o => o.Status).IsRequired();
        builder.Property(o => o.Total).HasPrecision(18, UnitPrice.DecimalPlaces);
        builder.HasIndex(o => o.Status);

        builder.Ignore(o => o.CanBeCancelled);
        builder.Ignore(o => o.IsOpen);
        builder.Ignore(o => o.Subtotal);
        builder.Ignore(o => o.DiscountTotal);

        // The order owns its lines.
        builder.HasMany(o => o.Lines)
            .WithOne()
            .HasForeignKey("OrderId")
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        // A customer cancelling while the admin ships the same order: only one save wins.
        builder.Property<byte[]>(RowVersion).IsRowVersion();
    }
}

internal sealed class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> builder)
    {
        builder.ToTable("OrderLines");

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
