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

    private static readonly string NumberingConstraint = $"""
        ("Status" = {(int)InvoiceStatus.Draft} AND "PublicNumber" IS NULL AND "NumberSequence" IS NULL AND "NumberSeries" IS NULL)
        OR ("Status" IN ({(int)InvoiceStatus.Issued}, {(int)InvoiceStatus.Paid}, {(int)InvoiceStatus.Overdue})
            AND "PublicNumber" IS NOT NULL AND "NumberSequence" IS NOT NULL AND "NumberSeries" IS NOT NULL)
        OR ("Status" = {(int)InvoiceStatus.Void}
            AND (("PublicNumber" IS NULL AND "NumberSequence" IS NULL AND "NumberSeries" IS NULL)
                OR ("PublicNumber" IS NOT NULL AND "NumberSequence" IS NOT NULL AND "NumberSeries" IS NOT NULL)))
        """;

    private static readonly string SourceConstraint = $"""
        ("SourceType" = {(int)FinancialDocumentSourceType.SubscriptionPurchase}
            AND "SubscriptionPurchaseId" IS NOT NULL AND "PaymentTransactionId" IS NULL
            AND "WalletTransactionId" IS NULL AND "ExternalSourceId" IS NULL)
        OR ("SourceType" = {(int)FinancialDocumentSourceType.PaymentTransaction}
            AND "SubscriptionPurchaseId" IS NULL AND "PaymentTransactionId" IS NOT NULL
            AND "WalletTransactionId" IS NULL AND "ExternalSourceId" IS NULL)
        OR ("SourceType" = {(int)FinancialDocumentSourceType.WalletFunding}
            AND "SubscriptionPurchaseId" IS NULL AND "PaymentTransactionId" IS NOT NULL
            AND "WalletTransactionId" IS NOT NULL AND "ExternalSourceId" IS NULL)
        OR ("SourceType" = {(int)FinancialDocumentSourceType.ExternalBusinessOperation}
            AND "SubscriptionPurchaseId" IS NULL AND "PaymentTransactionId" IS NULL
            AND "WalletTransactionId" IS NULL AND "ExternalSourceId" IS NOT NULL)
        """;

    private static readonly string SettlementConstraint = $"""
        ("Status" = {(int)InvoiceStatus.Paid}
            AND "SettlementPaymentTransactionId" IS NOT NULL AND "PaidAtUtc" IS NOT NULL)
        OR ("Status" <> {(int)InvoiceStatus.Paid}
            AND "SettlementPaymentTransactionId" IS NULL AND "PaidAtUtc" IS NULL)
        """;

    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable(
            "Invoices",
            SchemaNames.FinancialDocuments,
            tableBuilder =>
            {
                tableBuilder.HasCheckConstraint(
                    "CK_Invoices_Amounts",
                    "\"Subtotal\" >= 0 AND \"TotalDiscount\" >= 0 AND \"TaxAmount\" >= 0 AND \"GrandTotal\" >= 0");
                tableBuilder.HasCheckConstraint("CK_Invoices_Numbering", NumberingConstraint);
                tableBuilder.HasCheckConstraint("CK_Invoices_Source", SourceConstraint);
                tableBuilder.HasCheckConstraint("CK_Invoices_Settlement", SettlementConstraint);
            });
        builder.HasKey(invoice => invoice.Id);
        builder.HasAlternateKey(invoice => new { invoice.TenantId, invoice.Id }).HasName("AK_Invoices_TenantId_Id");
        builder.HasAlternateKey(invoice => new { invoice.TenantId, invoice.BillingAccountId, invoice.Id }).HasName("AK_Invoices_TenantId_BillingAccountId_Id");
        builder.Property(invoice => invoice.PublicNumber).HasMaxLength(FinancialDocumentNumbers.MaxPublicNumberLength);
        builder.Property(invoice => invoice.NumberSeries).HasMaxLength(FinancialDocumentNumbers.MaxSeriesLength);
        builder.Property(invoice => invoice.CurrencyCode).HasMaxLength(Invoice.MaxCurrencyCodeLength).IsFixedLength().IsRequired();
        builder.Property(invoice => invoice.Subtotal).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(invoice => invoice.TotalDiscount).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(invoice => invoice.TaxAmount).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(invoice => invoice.GrandTotal).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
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
