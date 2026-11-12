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
