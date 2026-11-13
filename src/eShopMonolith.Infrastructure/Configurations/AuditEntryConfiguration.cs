using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");

        // The id is made in code (sequential, like every entity): the database never generates one.
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.EntityType).HasMaxLength(AuditEntry.EntityTypeMaxLength).IsUnicode(false).IsRequired();
        builder.Property(e => e.Changes).HasMaxLength(AuditEntry.ChangesMaxLength);
        builder.Property(e => e.TraceId).HasMaxLength(AuditEntry.TraceIdMaxLength).IsUnicode(false);

        // Deleting an account keeps what it did but forgets who it was: SET NULL, in the same DELETE.
        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(e => e.ActorUserId)
            .OnDelete(DeleteBehavior.SetNull);

        // The activity page: newest first (and the retention: oldest first), one entity's history, one actor's changes.
        builder.HasIndex(e => e.OccurredAtUtc);
        builder.HasIndex(e => new { e.EntityType, e.EntityId });
        // (ActorUserId gets its index from the foreign key.)
    }
}
