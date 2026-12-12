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
    public const string SettlementPaymentUniqueIndexName = "UX_Invoices_Tenant_SettlementPayment";
    public const string SubscriptionPurchaseUniqueIndexName = "UX_Invoices_Tenant_SubscriptionPurchase_NotVoid";
    public const string SubscriptionRenewalUniqueIndexName = "UX_Invoices_Tenant_SubscriptionRenewal";
    public const string DocumentAlternateKeyName = "AK_Invoices_TenantId_BillingAccountId_Id_CurrencyId";

    private const int Draft = (int)InvoiceStatus.Draft;
    private const int Issued = (int)InvoiceStatus.Issued;
    private const int Paid = (int)InvoiceStatus.Paid;
    private const int Overdue = (int)InvoiceStatus.Overdue;
    private const int Void = (int)InvoiceStatus.Void;
    private const int SubscriptionSource = (int)FinancialDocumentSourceType.SubscriptionPurchase;
    private const int ExternalSource = (int)FinancialDocumentSourceType.ExternalBusinessOperation;
    private const int RenewalSource = (int)FinancialDocumentSourceType.SubscriptionRenewal;

    private static readonly string NumberingConstraint = $"""
        ("Status" = {Draft} AND "PublicNumber" IS NULL AND "NumberSequence" IS NULL AND "NumberSeries" IS NULL)
        OR ("Status" IN ({Issued}, {Paid}, {Overdue})
            AND "PublicNumber" IS NOT NULL AND "NumberSequence" IS NOT NULL AND "NumberSeries" IS NOT NULL)
        OR ("Status" = {Void}
            AND (("PublicNumber" IS NULL AND "NumberSequence" IS NULL AND "NumberSeries" IS NULL AND "IssuedAtUtc" IS NULL)
                OR ("PublicNumber" IS NOT NULL AND "NumberSequence" IS NOT NULL AND "NumberSeries" IS NOT NULL AND "IssuedAtUtc" IS NOT NULL)))
        """;

    private static readonly string SourceConstraint = $"""
        ("SourceType" = {SubscriptionSource}
            AND "SubscriptionPurchaseId" IS NOT NULL AND "SourcePaymentTransactionId" IS NOT NULL
            AND "SubscriptionRenewalId" IS NULL AND "ExternalSourceId" IS NULL)
        OR ("SourceType" = {RenewalSource}
            AND "SubscriptionRenewalId" IS NOT NULL AND "SubscriptionPurchaseId" IS NULL
            AND "SourcePaymentTransactionId" IS NULL AND "ExternalSourceId" IS NULL)
        OR ("SourceType" = {ExternalSource}
            AND "SubscriptionPurchaseId" IS NULL AND "SubscriptionRenewalId" IS NULL
            AND "SourcePaymentTransactionId" IS NULL
            AND "ExternalSourceId" IS NOT NULL AND char_length(btrim("ExternalSourceId")) > 0)
        """;

    private static readonly string SettlementConstraint = $"""
        ("Status" = {Paid}
            AND "SettlementPaymentTransactionId" IS NOT NULL AND "PaidAtUtc" IS NOT NULL
            AND (("SourceType" = {SubscriptionSource}
                    AND "SettlementPaymentTransactionId" = "SourcePaymentTransactionId")
                OR ("SourceType" = {RenewalSource} AND "SubscriptionRenewalId" IS NOT NULL)))
        OR ("Status" <> {Paid}
            AND "SettlementPaymentTransactionId" IS NULL AND "PaidAtUtc" IS NULL)
        """;

    private static readonly string AmountsConstraint = """
        "Subtotal" >= 0 AND "TotalDiscount" >= 0 AND "TaxAmount" >= 0 AND "GrandTotal" >= 0
        AND "TotalDiscount" <= "Subtotal"
        AND "GrandTotal" = "Subtotal" - "TotalDiscount" + "TaxAmount"
        """;

    private static readonly string CurrencyConstraint = $"""
        "CurrencyMinorUnitExponent" BETWEEN 0 AND {FinancialDocumentMoney.MaximumCurrencyDecimalPlaces}
        AND "CurrencyCode" ~ '^[A-Z][A-Z][A-Z]$'
        AND "Subtotal" = round("Subtotal", "CurrencyMinorUnitExponent")
        AND "TotalDiscount" = round("TotalDiscount", "CurrencyMinorUnitExponent")
        AND "TaxAmount" = round("TaxAmount", "CurrencyMinorUnitExponent")
        AND "GrandTotal" = round("GrandTotal", "CurrencyMinorUnitExponent")
        """;

    private static readonly string TimestampsConstraint = $"""
        ("DueAtUtc" IS NULL OR ("IssuedAtUtc" IS NOT NULL AND
            ("DueAtUtc" >= "IssuedAtUtc" OR
             ("SourceType" IN ({SubscriptionSource}, {RenewalSource}) AND "Status" IN ({Issued}, {Paid})))))
        AND ("Status" <> {Draft} OR ("IssuedAtUtc" IS NULL AND "LastStatusTransitionAtUtc" IS NULL))
        AND ("Status" NOT IN ({Issued}, {Paid}, {Overdue})
            OR ("IssuedAtUtc" IS NOT NULL AND "LastStatusTransitionAtUtc" >= "IssuedAtUtc"))
        AND ("Status" <> {Overdue} OR ("DueAtUtc" IS NOT NULL AND "LastStatusTransitionAtUtc" > "DueAtUtc"))
        AND ("Status" <> {Paid} OR "PaidAtUtc" <= "LastStatusTransitionAtUtc")
        AND (("Status" = {Void}) = ("VoidedAtUtc" IS NOT NULL AND "VoidReason" IS NOT NULL AND "VoidedBy" IS NOT NULL))
        AND ("Status" <> {Void} OR "LastStatusTransitionAtUtc" = "VoidedAtUtc")
        """;

    private static readonly string PartiesConstraint = $"""
        "IssuedAtUtc" IS NULL
        OR ("IssuerName" IS NOT NULL AND "IssuerCountryCode" IS NOT NULL
            AND "RecipientName" IS NOT NULL AND "RecipientCountryCode" IS NOT NULL)
        """;

    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable(
            "Invoices",
            SchemaNames.FinancialDocuments,
            tableBuilder =>
            {
                tableBuilder.HasCheckConstraint("CK_Invoices_Amounts", AmountsConstraint);
                tableBuilder.HasCheckConstraint("CK_Invoices_Currency", CurrencyConstraint);
                tableBuilder.HasCheckConstraint("CK_Invoices_Numbering", NumberingConstraint);
                tableBuilder.HasCheckConstraint("CK_Invoices_Source", SourceConstraint);
                tableBuilder.HasCheckConstraint("CK_Invoices_Settlement", SettlementConstraint);
                tableBuilder.HasCheckConstraint("CK_Invoices_Timestamps", TimestampsConstraint);
                tableBuilder.HasCheckConstraint("CK_Invoices_Parties", PartiesConstraint);
            });
        builder.HasKey(invoice => invoice.Id);
        builder.HasAlternateKey(invoice => new { invoice.TenantId, invoice.BillingAccountId, invoice.Id, invoice.CurrencyId })
            .HasName(DocumentAlternateKeyName);
        builder.Property(invoice => invoice.PublicNumber).HasMaxLength(FinancialDocumentNumbers.MaxPublicNumberLength);
        builder.Property(invoice => invoice.NumberSeries).HasMaxLength(FinancialDocumentNumbers.MaxSeriesLength);
        builder.Property(invoice => invoice.CurrencyCode).HasMaxLength(Invoice.MaxCurrencyCodeLength).IsFixedLength().IsRequired();
        // The column keeps its original name; it stores the currency's decimal places, not a monetary scale factor.
        builder.Property(invoice => invoice.CurrencyDecimalPlaces).HasColumnName("CurrencyMinorUnitExponent");
        builder.Property(invoice => invoice.Subtotal).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(invoice => invoice.TotalDiscount).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(invoice => invoice.TaxAmount).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(invoice => invoice.GrandTotal).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(invoice => invoice.ExternalSourceId).HasMaxLength(Invoice.MaxExternalSourceIdLength);
        builder.Property(invoice => invoice.VoidReason).HasMaxLength(Invoice.MaxVoidReasonLength);
        builder.Property(invoice => invoice.VoidedBy).HasMaxLength(Invoice.MaxVoidedByLength);
        builder.Property(invoice => invoice.RowVersion).IsRowVersion();
        builder.HasMany(invoice => invoice.Lines).WithOne().HasForeignKey(line => line.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(invoice => invoice.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
        ConfigureParty(builder.OwnsOne(invoice => invoice.Issuer), "Issuer");
        ConfigureParty(builder.OwnsOne(invoice => invoice.Recipient), "Recipient");

        builder.HasIndex(invoice => new { invoice.TenantId, invoice.PublicNumber })
            .IsUnique()
            .HasDatabaseName(PublicNumberUniqueIndexName)
            .HasFilter("\"PublicNumber\" IS NOT NULL");
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.NumberSeries, invoice.NumberSequence })
            .IsUnique()
            .HasDatabaseName(SequenceUniqueIndexName)
            .HasFilter("\"NumberSequence\" IS NOT NULL");

        // A verified payment settles at most one invoice. Retries for the same invoice are idempotent in the domain.
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.SettlementPaymentTransactionId })
            .IsUnique()
            .HasDatabaseName(SettlementPaymentUniqueIndexName)
            .HasFilter("\"SettlementPaymentTransactionId\" IS NOT NULL");

        // An obligation keeps one invoice for its entire lifetime, including after voiding.
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.SubscriptionPurchaseId })
            .IsUnique()
            .HasDatabaseName(SubscriptionPurchaseUniqueIndexName)
            .HasFilter("\"SubscriptionPurchaseId\" IS NOT NULL");
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.SubscriptionRenewalId })
            .IsUnique()
            .HasDatabaseName(SubscriptionRenewalUniqueIndexName)
            .HasFilter("\"SubscriptionRenewalId\" IS NOT NULL");
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.BillingAccountId, invoice.CreatedAtUtc });

        // Read paths: customer lists filter by billing account and order by issuance; administrative lists order
        // across tenants by issuance with the id as tie-breaker.
        builder.HasIndex(invoice => new { invoice.TenantId, invoice.BillingAccountId, invoice.IssuedAtUtc })
            .HasDatabaseName("IX_Invoices_TenantId_BillingAccountId_IssuedAtUtc");
        builder.HasIndex(invoice => new { invoice.IssuedAtUtc, invoice.Id })
            .HasDatabaseName("IX_Invoices_IssuedAtUtc_Id");

        builder.HasOne<BillingAccount>()
            .WithMany()
            .HasForeignKey(invoice => new { invoice.TenantId, invoice.BillingAccountId, invoice.BillingAccountOwnerType })
            .HasPrincipalKey(account => new { account.TenantId, account.Id, account.OwnerType })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Currency>().WithMany().HasForeignKey(invoice => invoice.CurrencyId).OnDelete(DeleteBehavior.Restrict);

        // The purchase must belong to the same tenant, BillingAccount and currency, and fix the source payment.
        builder.HasOne<SubscriptionPurchase>()
            .WithMany()
            .HasForeignKey(invoice => new
            {
                invoice.TenantId,
                invoice.BillingAccountId,
                invoice.SubscriptionPurchaseId,
                invoice.CurrencyId,
                invoice.SourcePaymentTransactionId
            })
            .HasPrincipalKey(purchase => new
            {
                purchase.TenantId,
                purchase.BillingAccountId,
                purchase.Id,
                purchase.ExpectedCurrencyId,
                purchase.PaymentTransactionId
            })
            .HasConstraintName("FK_Invoices_SubscriptionPurchases_Source")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentTransaction>()
            .WithMany()
            .HasForeignKey(invoice => new { invoice.TenantId, invoice.SourcePaymentTransactionId, invoice.CurrencyId })
            .HasPrincipalKey(payment => new { payment.TenantId, payment.Id, payment.CurrencyId })
            .HasConstraintName("FK_Invoices_PaymentTransactions_SourcePayment")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SubscriptionRenewal>()
            .WithMany()
            .HasForeignKey(invoice => new
            {
                invoice.TenantId,
                invoice.BillingAccountId,
                invoice.SubscriptionRenewalId,
                invoice.CurrencyId
            })
            .HasPrincipalKey(renewal => new
            {
                renewal.TenantId,
                renewal.BillingAccountId,
                renewal.Id,
                renewal.CurrencyId
            })
            .HasConstraintName("FK_Invoices_SubscriptionRenewals_Source")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentTransaction>()
            .WithMany()
            .HasForeignKey(invoice => new { invoice.TenantId, invoice.SettlementPaymentTransactionId, invoice.CurrencyId })
            .HasPrincipalKey(payment => new { payment.TenantId, payment.Id, payment.CurrencyId })
            .HasConstraintName("FK_Invoices_PaymentTransactions_SettlementPayment")
            .OnDelete(DeleteBehavior.Restrict);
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
