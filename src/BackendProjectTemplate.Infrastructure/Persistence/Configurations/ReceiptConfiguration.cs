using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class ReceiptConfiguration : IEntityTypeConfiguration<Receipt>
{
    public const string PublicNumberUniqueIndexName = "UX_Receipts_Tenant_PublicNumber";
    public const string OriginalPaymentUniqueIndexName = "UX_Receipts_Tenant_OriginalPayment";

    private const int OriginalVerifiedPayment = (int)ReceiptIssuancePurpose.OriginalVerifiedPayment;

    public void Configure(EntityTypeBuilder<Receipt> builder)
    {
        builder.ToTable(
            "Receipts",
            SchemaNames.FinancialDocuments,
            tableBuilder =>
            {
                tableBuilder.HasCheckConstraint(
                    "CK_Receipts_Amount",
                    "\"AmountReceived\" > 0 AND \"AmountReceived\" = round(\"AmountReceived\", \"CurrencyMinorUnitExponent\")");
                tableBuilder.HasCheckConstraint(
                    "CK_Receipts_Currency",
                    $"\"CurrencyMinorUnitExponent\" BETWEEN 0 AND {FinancialDocumentMoney.MaximumCurrencyDecimalPlaces} " +
                    "AND \"CurrencyCode\" ~ '^[A-Z]{3}$'");
                tableBuilder.HasCheckConstraint(
                    "CK_Receipts_Source",
                    $"\"SourceType\" = {(int)FinancialDocumentSourceType.PaymentTransaction}");

                // Only approved purposes may exist; adding one is an explicit schema change.
                tableBuilder.HasCheckConstraint(
                    "CK_Receipts_IssuancePurpose",
                    $"\"IssuancePurpose\" IN ({OriginalVerifiedPayment})");
                tableBuilder.HasCheckConstraint(
                    "CK_Receipts_Timestamps",
                    "\"IssuedAtUtc\" >= \"VerifiedPaymentAtUtc\"");
            });
        builder.HasKey(receipt => receipt.Id);
        builder.Property(receipt => receipt.PublicNumber).HasMaxLength(FinancialDocumentNumbers.MaxPublicNumberLength).IsRequired();
        builder.Property(receipt => receipt.NumberSeries).HasMaxLength(FinancialDocumentNumbers.MaxSeriesLength).IsRequired();
        builder.Property(receipt => receipt.CurrencyCode).HasMaxLength(3).IsFixedLength().IsRequired();
        // The column keeps its original name; it stores the currency's decimal places, not a monetary scale factor.
        builder.Property(receipt => receipt.CurrencyDecimalPlaces).HasColumnName("CurrencyMinorUnitExponent");
        builder.Property(receipt => receipt.ProviderReference).HasMaxLength(Receipt.MaxProviderReferenceLength);
        builder.Property(receipt => receipt.Description).HasMaxLength(Receipt.MaxDescriptionLength).IsRequired();
        builder.Property(receipt => receipt.AmountReceived)
            .HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale)
            .IsRequired();
        ConfigureParty(builder.OwnsOne(receipt => receipt.Issuer), "Issuer");
        ConfigureParty(builder.OwnsOne(receipt => receipt.Recipient), "Recipient");
        builder.HasIndex(receipt => new { receipt.TenantId, receipt.PublicNumber }).IsUnique().HasDatabaseName(PublicNumberUniqueIndexName);
        builder.HasIndex(receipt => new { receipt.TenantId, receipt.NumberSeries, receipt.NumberSequence }).IsUnique();

        // One original receipt per verified payment, whatever else a request varies.
        builder.HasIndex(receipt => new { receipt.TenantId, receipt.PaymentTransactionId })
            .IsUnique()
            .HasDatabaseName(OriginalPaymentUniqueIndexName)
            .HasFilter($"\"IssuancePurpose\" = {OriginalVerifiedPayment}");
        builder.HasIndex(receipt => new { receipt.TenantId, receipt.BillingAccountId, receipt.RelatedInvoiceId, receipt.CurrencyId });

        // Read paths: customer lists by billing account and administrative cross-tenant lists, both ordered by issuance.
        builder.HasIndex(receipt => new { receipt.TenantId, receipt.BillingAccountId, receipt.IssuedAtUtc })
            .HasDatabaseName("IX_Receipts_TenantId_BillingAccountId_IssuedAtUtc");
        builder.HasIndex(receipt => new { receipt.IssuedAtUtc, receipt.Id })
            .HasDatabaseName("IX_Receipts_IssuedAtUtc_Id");

        builder.HasOne<BillingAccount>()
            .WithMany()
            .HasForeignKey(receipt => new { receipt.TenantId, receipt.BillingAccountId, receipt.BillingAccountOwnerType })
            .HasPrincipalKey(account => new { account.TenantId, account.Id, account.OwnerType })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Currency>().WithMany().HasForeignKey(receipt => receipt.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentTransaction>()
            .WithMany()
            .HasForeignKey(receipt => new { receipt.TenantId, receipt.PaymentTransactionId, receipt.CurrencyId })
            .HasPrincipalKey(payment => new { payment.TenantId, payment.Id, payment.CurrencyId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Invoice>()
            .WithMany()
            .HasForeignKey(receipt => new { receipt.TenantId, receipt.BillingAccountId, receipt.RelatedInvoiceId, receipt.CurrencyId })
            .HasPrincipalKey(invoice => new { invoice.TenantId, invoice.BillingAccountId, invoice.Id, invoice.CurrencyId })
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureParty(OwnedNavigationBuilder<Receipt, DocumentPartySnapshot> party, string prefix)
    {
        party.Property(value => value.Name).HasColumnName($"{prefix}Name").HasMaxLength(DocumentPartySnapshot.MaxNameLength).IsRequired();
        party.Property(value => value.AddressLine1).HasColumnName($"{prefix}AddressLine1").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.AddressLine2).HasColumnName($"{prefix}AddressLine2").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.City).HasColumnName($"{prefix}City").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.Region).HasColumnName($"{prefix}Region").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.PostalCode).HasColumnName($"{prefix}PostalCode").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.CountryCode).HasColumnName($"{prefix}CountryCode").HasMaxLength(DocumentPartySnapshot.MaxCountryCodeLength).IsRequired();
        party.Property(value => value.Email).HasColumnName($"{prefix}Email").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.Phone).HasColumnName($"{prefix}Phone").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.TaxIdentifier).HasColumnName($"{prefix}TaxIdentifier").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        party.Property(value => value.OwnerId).HasColumnName($"{prefix}OwnerId");
    }
}
