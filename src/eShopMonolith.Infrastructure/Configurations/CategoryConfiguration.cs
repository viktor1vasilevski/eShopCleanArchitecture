using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    /// <summary>Shadow property: the domain does not need it, only persistence does.</summary>
    public const string RowVersion = "RowVersion";

    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories");

        // Value object as an owned type: stored as the plain column "Name" of the Categories table.
        builder.OwnsOne(c => c.Name, name =>
        {
            name.Property(n => n.Value)
                .HasColumnName("Name")
                .HasMaxLength(CategoryName.MaxLength)
                .IsRequired();

            // The database enforces uniqueness, so two simultaneous requests cannot both succeed.
            name.HasIndex(n => n.Value).IsUnique();
        });
        builder.Navigation(c => c.Name).IsRequired();

        builder.Property(c => c.Description).HasMaxLength(Category.DescriptionMaxLength);

        // Real foreign key between the two tables. Restrict: a category that still has products cannot be deleted.
        builder.HasMany(c => c.Products)
            .WithOne(p => p.Category)
            .HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        // The read-only collection is backed by the private _products list.
        builder.Navigation(c => c.Products).UsePropertyAccessMode(PropertyAccessMode.Field);

        // SQL Server rowversion, as on products (Phase 20): the admin in the browser and Claude through MCP editing the
        // same category at once -> the second save fails instead of silently overwriting the first.
        builder.Property<byte[]>(RowVersion).IsRowVersion();
    }
}
