using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");

        builder.Property(c => c.UserId).HasMaxLength(Customer.UserIdMaxLength).IsRequired();

        // One customer per Identity user. The domain does not know AppUser, so the relationship is configured here
        // without a navigation. Cascade: deleting the account deletes the customer (and, through Reviews, their reviews).
        builder.HasOne<AppUser>()
            .WithOne()
            .HasForeignKey<Customer>(c => c.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => c.UserId).IsUnique();

        builder.OwnsOne(c => c.DisplayName, name =>
        {
            name.Property(n => n.Value).HasColumnName("DisplayName").HasMaxLength(DisplayName.MaxLength).IsRequired();
        });
        builder.Navigation(c => c.DisplayName).IsRequired();
    }
}
