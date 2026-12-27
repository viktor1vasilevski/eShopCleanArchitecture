using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eShopMonolith.Infrastructure.Configurations;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    /// <summary>Shadow property: the domain only goes from the order to its payment.</summary>
    public const string OrderId = "OrderId";

    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments", t => t.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0"));

        // Restrict: a record of money does not disappear with something else.
        builder.HasOne<Order>()
            .WithOne(o => o.Payment)
            .HasForeignKey<Payment>(OrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(p => p.Provider).HasMaxLength(Payment.ProviderMaxLength).IsUnicode(false).IsRequired();
        builder.Property(p => p.Status).IsRequired();
        // Defaults and sentinel: see Order.PaymentMethod. The version before knows only the provider's page.
        builder.Property(p => p.Channel).HasDefaultValue(PaymentChannel.ProviderPage).HasSentinel((PaymentChannel)0);
        builder.Property(p => p.DeclinedCards).HasDefaultValue(0);
        builder.Property(p => p.Amount).HasPrecision(18, UnitPrice.DecimalPlaces);
        builder.Property(p => p.Currency).HasMaxLength(Payment.CurrencyLength).IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(p => p.ProviderReference).HasMaxLength(Payment.ReferenceMaxLength).IsUnicode(false);
        builder.Property(p => p.ApprovalUrl).HasMaxLength(Payment.ApprovalUrlMaxLength).IsUnicode(false);
        builder.Property(p => p.CaptureReference).HasMaxLength(Payment.ReferenceMaxLength).IsUnicode(false);

        // One purchase at the provider never pays two orders.
        builder.HasIndex(p => new { p.Provider, p.ProviderReference })
            .IsUnique()
            .HasFilter("[ProviderReference] IS NOT NULL");

        // The background work's question: what is not finished. Finished payments, soon almost all of them, stay out.
        builder.HasIndex(p => new { p.Status, p.CreatedAtUtc })
            .HasFilter($"[Status] IN ({(int)PaymentStatus.Started}, {(int)PaymentStatus.RefundPending})")
            .HasDatabaseName("IX_Payments_Unfinished");

        // Its own, because a refund changes the payment and not the order.
        builder.Property<byte[]>(OrderConfiguration.RowVersion).IsRowVersion();
    }
}
