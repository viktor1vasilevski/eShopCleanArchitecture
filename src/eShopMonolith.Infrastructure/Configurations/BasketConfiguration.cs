using eShopMonolith.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class BasketConfiguration : IEntityTypeConfiguration<Basket>
{
    public void Configure(EntityTypeBuilder<Basket> builder)
    {
        builder.ToTable("Baskets");
        builder.Ignore(b => b.IsEmpty);

        // One basket per customer; it goes with the customer.
        builder.HasOne(b => b.Customer)
            .WithOne()
            .HasForeignKey<Basket>(b => b.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        // The basket owns its lines: a line removed from the collection is deleted.
        builder.HasMany(b => b.Items)
            .WithOne()
            .HasForeignKey("BasketId")
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(b => b.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class BasketItemConfiguration : IEntityTypeConfiguration<BasketItem>
{
    public void Configure(EntityTypeBuilder<BasketItem> builder)
    {
        builder.ToTable("BasketItems", t => t.HasCheckConstraint("CK_BasketItems_Quantity", "[Quantity] BETWEEN 1 AND 99"));

        // Products are never deleted (only hidden): Restrict.
        builder.HasOne(i => i.Product)
            .WithMany()
            .HasForeignKey(i => i.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.OwnsOne(i => i.Quantity, quantity => quantity.Property(q => q.Value).HasColumnName("Quantity").IsRequired());
        builder.Navigation(i => i.Quantity).IsRequired();

        // One line per product in a basket.
        builder.HasIndex("BasketId", nameof(BasketItem.ProductId)).IsUnique();
    }
}
