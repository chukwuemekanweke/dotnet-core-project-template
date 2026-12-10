using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public const string PublicNumberUniqueIndexName = "UX_Invoices_Tenant_PublicNumber";
    public const string SequenceUniqueIndexName = "UX_Invoices_Tenant_Series_Sequence";

    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable(
            "Invoices",
            SchemaNames.FinancialDocuments,
            tableBuilder =>
            {
                tableBuilder.HasCheckConstraint("CK_Invoices_Amounts", "\"SubtotalMinorUnits\" >= 0 AND \"TotalDiscountMinorUnits\" >= 0 AND \"TaxMinorUnits\" >= 0 AND \"GrandTotalMinorUnits\" >= 0");
                tableBuilder.HasCheckConstraint("CK_Invoices_Numbering", "(\"Status\" = 1 AND \"PublicNumber\" IS NULL AND \"NumberSequence\" IS NULL AND \"NumberSeries\" IS NULL) OR (\"Status\" <> 1 AND \"PublicNumber\" IS NOT NULL AND \"NumberSequence\" IS NOT NULL AND \"NumberSeries\" IS NOT NULL) OR (\"Status\" = 5)");
                tableBuilder.HasCheckConstraint(
                    "CK_Invoices_Source",
                    "(\"SourceType\" = 1 AND \"SubscriptionPurchaseId\" IS NOT NULL AND \"PaymentTransactionId\" IS NULL AND \"WalletTransactionId\" IS NULL AND \"ExternalSourceId\" IS NULL) OR " +
                    "(\"SourceType\" = 2 AND \"SubscriptionPurchaseId\" IS NULL AND \"PaymentTransactionId\" IS NOT NULL AND \"WalletTransactionId\" IS NULL AND \"ExternalSourceId\" IS NULL) OR " +
                    "(\"SourceType\" = 3 AND \"SubscriptionPurchaseId\" IS NULL AND \"PaymentTransactionId\" IS NOT NULL AND \"WalletTransactionId\" IS NOT NULL AND \"ExternalSourceId\" IS NULL) OR " +
                    "(\"SourceType\" = 4 AND \"SubscriptionPurchaseId\" IS NULL AND \"PaymentTransactionId\" IS NULL AND \"WalletTransactionId\" IS NULL AND \"ExternalSourceId\" IS NOT NULL)");
                tableBuilder.HasCheckConstraint(
                    "CK_Invoices_Settlement",
                    "(\"Status\" = 3 AND \"SettlementPaymentTransactionId\" IS NOT NULL AND \"PaidAtUtc\" IS NOT NULL) OR " +
                    "(\"Status\" <> 3 AND \"SettlementPaymentTransactionId\" IS NULL AND \"PaidAtUtc\" IS NULL)");
            });
        builder.HasKey(invoice => invoice.Id);
        builder.HasAlternateKey(invoice => new { invoice.TenantId, invoice.Id }).HasName("AK_Invoices_TenantId_Id");
        builder.HasAlternateKey(invoice => new { invoice.TenantId, invoice.BillingAccountId, invoice.Id }).HasName("AK_Invoices_TenantId_BillingAccountId_Id");
        builder.Property(invoice => invoice.PublicNumber).HasMaxLength(FinancialDocumentNumbers.MaxPublicNumberLength);
        builder.Property(invoice => invoice.NumberSeries).HasMaxLength(FinancialDocumentNumbers.MaxSeriesLength);
        builder.Property(invoice => invoice.CurrencyCode).HasMaxLength(Invoice.MaxCurrencyCodeLength).IsFixedLength().IsRequired();
        builder.Property(invoice => invoice.ExternalSourceId).HasMaxLength(100);
        builder.Property(invoice => invoice.VoidReason).HasMaxLength(Invoice.MaxVoidReasonLength);
        builder.Property(invoice => invoice.VoidedBy).HasMaxLength(200);
        builder.Property(invoice => invoice.RowVersion).IsRowVersion();
        builder.Ignore(invoice => invoice.Lines);
        builder.HasMany<InvoiceLine>("_lines").WithOne().HasForeignKey(line => line.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
        ConfigureParty(builder.OwnsOne(invoice => invoice.Issuer), "Issuer");
        ConfigureParty(builder.OwnsOne(invoice => invoice.Recipient), "Recipient");
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.PublicNumber }).IsUnique().HasDatabaseName(PublicNumberUniqueIndexName).HasFilter("\"PublicNumber\" IS NOT NULL");
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.NumberSeries, invoice.NumberSequence }).IsUnique().HasDatabaseName(SequenceUniqueIndexName).HasFilter("\"NumberSequence\" IS NOT NULL");
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.BillingAccountId, invoice.CreatedAtUtc });
        builder.HasOne<BillingAccount>().WithMany().HasForeignKey(invoice => new { invoice.TenantId, invoice.BillingAccountId, invoice.BillingAccountOwnerType }).HasPrincipalKey(account => new { account.TenantId, account.Id, account.OwnerType }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Currency>().WithMany().HasForeignKey(invoice => invoice.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SubscriptionPurchase>().WithMany().HasForeignKey(invoice => new { invoice.TenantId, invoice.SubscriptionPurchaseId }).HasPrincipalKey(purchase => new { purchase.TenantId, purchase.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentTransaction>().WithMany().HasForeignKey(invoice => new { invoice.TenantId, invoice.PaymentTransactionId }).HasPrincipalKey(payment => new { payment.TenantId, payment.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentTransaction>().WithMany().HasForeignKey(invoice => new { invoice.TenantId, invoice.SettlementPaymentTransactionId }).HasPrincipalKey(payment => new { payment.TenantId, payment.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WalletTransaction>().WithMany().HasForeignKey(invoice => invoice.WalletTransactionId).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureParty(OwnedNavigationBuilder<Invoice, DocumentPartySnapshot> party, string prefix)
    {
        party.Property(value => value.Name).HasColumnName($"{prefix}Name").HasMaxLength(DocumentPartySnapshot.MaxNameLength);
        party.Property(value => value.AddressLine1).HasColumnName($"{prefix}AddressLine1").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.AddressLine2).HasColumnName($"{prefix}AddressLine2").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.City).HasColumnName($"{prefix}City").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.Region).HasColumnName($"{prefix}Region").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.PostalCode).HasColumnName($"{prefix}PostalCode").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.CountryCode).HasColumnName($"{prefix}CountryCode").HasMaxLength(DocumentPartySnapshot.MaxCountryCodeLength);
        party.Property(value => value.Email).HasColumnName($"{prefix}Email").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.Phone).HasColumnName($"{prefix}Phone").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.TaxIdentifier).HasColumnName($"{prefix}TaxIdentifier").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.OwnerId).HasColumnName($"{prefix}OwnerId");
    }
}
