using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class DiscountConfiguration : IEntityTypeConfiguration<Discount>
{
    /// <summary>Shadow property: only persistence needs it.</summary>
    public const string RowVersion = "RowVersion";

    public void Configure(EntityTypeBuilder<Discount> builder)
    {
        builder.ToTable("Discounts", table =>
        {
            // The domain already guarantees these; the database keeps them true even for hand-written SQL.
            table.HasCheckConstraint("CK_Discounts_Target",
                "([Scope] = 1 AND [ProductId] IS NOT NULL AND [CategoryId] IS NULL) OR ([Scope] = 2 AND [CategoryId] IS NOT NULL AND [ProductId] IS NULL)");
            table.HasCheckConstraint("CK_Discounts_Dates", "[EndsAtUtc] IS NULL OR [EndsAtUtc] > [StartsAtUtc]");
        });

        builder.OwnsOne(d => d.Name, name =>
            name.Property(n => n.Value).HasColumnName("Name").HasMaxLength(DiscountName.MaxLength).IsRequired());
        builder.Navigation(d => d.Name).IsRequired();

        builder.Property(d => d.Type).IsRequired();
        builder.Property(d => d.Value).HasPrecision(18, UnitPrice.DecimalPlaces).IsRequired();
        builder.Property(d => d.Scope).IsRequired();
        builder.Property(d => d.StartsAtUtc).IsRequired();
        builder.Property(d => d.IsEnabled).IsRequired();
        builder.Ignore(d => d.Label);

        // Real navigations to the target. Cascade: a deleted (empty) category takes its discounts with it;
        // orders keep their own copy of a discount, nothing else refers to it.
        builder.HasOne(d => d.Product)
            .WithMany()
            .HasForeignKey(d => d.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(d => d.Category)
            .WithMany()
            .HasForeignKey(d => d.CategoryId)
            .OnDelete(DeleteBehavior.Cascade);

        // "Active now" is asked on every catalog page: enabled + date range.
        builder.HasIndex(d => new { d.IsEnabled, d.StartsAtUtc, d.EndsAtUtc });

        builder.Property<byte[]>(RowVersion).IsRowVersion();
    }
}
