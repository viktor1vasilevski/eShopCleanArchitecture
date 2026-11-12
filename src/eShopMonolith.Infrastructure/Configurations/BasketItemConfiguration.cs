using eShopMonolith.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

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
