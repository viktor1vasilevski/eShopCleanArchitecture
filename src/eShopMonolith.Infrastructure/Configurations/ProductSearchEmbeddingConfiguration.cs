using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class ProductSearchEmbeddingConfiguration : IEntityTypeConfiguration<ProductSearchEmbedding>
{
    public void Configure(EntityTypeBuilder<ProductSearchEmbedding> builder)
    {
        builder.ToTable("ProductSearchEmbeddings");
        builder.HasKey(e => e.ProductId);

        builder.Property(e => e.Vector).HasColumnType($"vector({ProductSearchEmbedding.Dimensions})").IsRequired();
        // nvarchar(max): the database builds the text (ProductSearchText) and compares it with this one.
        builder.Property(e => e.SourceText).IsRequired();
        builder.Property(e => e.EmbeddedAtUtc).IsRequired();

        // No navigation on Product: the domain knows nothing of the search index. Deleting a product deletes its vector.
        builder.HasOne<Product>()
            .WithOne()
            .HasForeignKey<ProductSearchEmbedding>(e => e.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
