using BackendProjectTemplate.Domain.Common.Money;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class SubscriptionRenewalConfiguration : IEntityTypeConfiguration<SubscriptionRenewal>
{
    public void Configure(EntityTypeBuilder<SubscriptionRenewal> builder)
    {
        builder.ToTable("SubscriptionRenewals", SchemaNames.Payments);
        builder.HasKey(renewal => renewal.Id);
        builder.HasAlternateKey(renewal => new { renewal.TenantId, renewal.BillingAccountId, renewal.Id, renewal.CurrencyId })
            .HasName("AK_SubscriptionRenewals_TenantId_BillingAccountId_Id_CurrencyId");
        builder.Property(renewal => renewal.ExpectedPrice).HasPrecision(MonetaryAmount.Precision, MonetaryAmount.Scale).IsRequired();
        builder.Property(renewal => renewal.PlanCode).HasMaxLength(SubscriptionPlan.MaxCodeLength);
        builder.Property(renewal => renewal.PlanName).HasMaxLength(SubscriptionPlan.MaxNameLength);
        builder.Property(renewal => renewal.RowVersion).IsRowVersion();
        builder.Ignore(renewal => renewal.IsOpenForCancellation);
        builder.Ignore(renewal => renewal.HasUnresolvedAttempt);
        builder.Ignore(renewal => renewal.SucceededAttempt);
        builder.Ignore(renewal => renewal.IsObligationExtinguished);
        builder.HasIndex(renewal => new { renewal.SubscriptionId, renewal.TargetPeriodStartUtc }).IsUnique();
        builder.HasIndex(renewal => new { renewal.Status, renewal.NextRetryAtUtc });
        builder.HasOne<Subscription>().WithMany().HasForeignKey(renewal => renewal.SubscriptionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(renewal => renewal.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BillingAccount>()
            .WithMany()
            .HasForeignKey(renewal => new { renewal.TenantId, renewal.BillingAccountId })
            .HasPrincipalKey(account => new { account.TenantId, account.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Stakeholder>()
            .WithMany()
            .HasForeignKey(renewal => new { renewal.TenantId, renewal.PayerStakeholderId })
            .HasPrincipalKey(stakeholder => new { stakeholder.TenantId, stakeholder.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentTransaction>()
            .WithMany()
            .HasForeignKey(renewal => new { renewal.TenantId, Id = renewal.PayerSourcePaymentTransactionId, renewal.CurrencyId })
            .HasPrincipalKey(payment => new { payment.TenantId, payment.Id, payment.CurrencyId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Currency>().WithMany().HasForeignKey(renewal => renewal.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(renewal => renewal.Attempts)
            .WithOne()
            .HasForeignKey(attempt => attempt.RenewalId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
