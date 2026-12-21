using eShopMonolith.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class AssistantUsageConfiguration : IEntityTypeConfiguration<AssistantUsage>
{
    public void Configure(EntityTypeBuilder<AssistantUsage> builder)
    {
        builder.ToTable("AssistantUsages");

        // One counter per customer and day: two first messages at once cannot both start one.
        builder.HasIndex(u => new { u.CustomerId, u.Day }).IsUnique();

        // A counter goes with its customer.
        builder.HasOne(u => u.Customer)
            .WithMany()
            .HasForeignKey(u => u.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
