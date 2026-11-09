using eShopMonolith.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    /// <summary>Shadow property: only persistence needs it (see <see cref="ProductConfiguration.RowVersion"/>).</summary>
    public const string RowVersion = "RowVersion";

    public void Configure(EntityTypeBuilder<Review> builder)
    {
        builder.ToTable("Reviews", t => t.HasCheckConstraint("CK_Reviews_Rating", "[Rating] BETWEEN 1 AND 5"));

        // Real foreign keys (plain monolith). Products are never deleted (only hidden): Restrict.
        builder.HasOne(r => r.Product)
            .WithMany(p => p.Reviews)
            .HasForeignKey(r => r.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(r => r.Product);

        // The customer's reviews go with the customer.
        builder.HasOne(r => r.Customer)
            .WithMany(c => c.Reviews)
            .HasForeignKey(r => r.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.OwnsOne(r => r.Rating, rating =>
        {
            rating.Property(v => v.Value).HasColumnName("Rating").IsRequired();
        });
        builder.Navigation(r => r.Rating).IsRequired();

        builder.Property(r => r.Title).HasMaxLength(Review.TitleMaxLength);
        builder.Property(r => r.Text).HasMaxLength(Review.TextMaxLength).IsRequired();
        builder.Property(r => r.RejectionReason).HasMaxLength(Review.RejectionReasonMaxLength);

        // Stored as its number (1, 2, 3); the enum has no 0, so a missing value cannot look valid.
        builder.Property(r => r.Status).IsRequired();
        builder.Ignore(r => r.IsPublic);

        // One review per customer and product (the service checks first; this catches races).
        builder.HasIndex(r => new { r.CustomerId, r.ProductId }).IsUnique();
        // The shop reads approved reviews of one product; the admin lists by status.
        builder.HasIndex(r => new { r.ProductId, r.Status });
        builder.HasIndex(r => r.Status);

        builder.Property<byte[]>(RowVersion).IsRowVersion();
    }
}
