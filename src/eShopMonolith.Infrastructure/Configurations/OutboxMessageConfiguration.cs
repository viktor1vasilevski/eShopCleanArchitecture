using eShopMonolith.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");

        builder.Property(m => m.Type).HasMaxLength(OutboxMessage.TypeMaxLength).IsUnicode(false).IsRequired();
        builder.Property(m => m.Payload).IsRequired(); // nvarchar(max): the serialized message
        builder.Property(m => m.LastError).HasMaxLength(OutboxMessage.LastErrorMaxLength);
        builder.Ignore(m => m.IsSent);

        // Messages belong to a customer: deleting the account deletes them (they contain the e-mail address).
        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(m => m.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        // The processor asks "not sent, not given up, due – oldest first" every few seconds. Finished rows are not in
        // the index, so it stays small however many messages were sent.
        builder.HasIndex(m => new { m.NextAttemptAtUtc, m.OccurredAtUtc })
            .HasFilter("[SentAtUtc] IS NULL AND [FailedAtUtc] IS NULL")
            .HasDatabaseName("IX_OutboxMessages_Due");
    }
}
