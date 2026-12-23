using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    /// <summary>Shadow property: only persistence needs it.</summary>
    public const string RowVersion = "RowVersion";

    public const string NumberSequence = "OrderNumbers";

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");

        builder.Property(o => o.Number).HasMaxLength(Order.NumberMaxLength).IsUnicode(false).IsRequired();
        builder.HasIndex(o => o.Number).IsUnique();

        // SET NULL: an order outlives a deleted account (it is anonymised first).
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
        // A default in the database too: during a deployment the version before writes orders without this column.
        // The sentinel tells EF Core that 0, which is no payment method, is the only value it leaves to that default.
        builder.Property(o => o.PaymentMethod).HasDefaultValue(PaymentMethod.OnDelivery).HasSentinel((PaymentMethod)0);
        builder.Property(o => o.Total).HasPrecision(18, UnitPrice.DecimalPlaces);
        builder.HasIndex(o => o.Status);
        // The admin list and the MCP tool ListOrders sort by the order date and filter a date range.
        builder.HasIndex(o => o.CreatedAtUtc);

        builder.Ignore(o => o.CanBeCancelled);
        builder.Ignore(o => o.IsOpen);
        builder.Ignore(o => o.Subtotal);
        builder.Ignore(o => o.DiscountTotal);

        builder.HasMany(o => o.Lines)
            .WithOne()
            .HasForeignKey("OrderId")
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        // A customer cancelling while the admin ships the same order: only one save wins.
        builder.Property<byte[]>(RowVersion).IsRowVersion();
    }
}
