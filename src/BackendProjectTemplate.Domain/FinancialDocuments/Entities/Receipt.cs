using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Entities;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Entities;

/// <summary>
/// Immutable evidence of a verified external collection. It does not claim that a wallet was credited or that a
/// subscription was fulfilled; those are separate payment-domain outcomes. <see cref="VerifiedPaymentAtUtc"/> is
/// the financial event and <see cref="IssuedAtUtc"/> the document creation instant, never earlier than it.
/// </summary>
public sealed class Receipt : Entity, IAggregateRoot
{
    public const int CurrentDocumentVersion = 1;

    /// <summary>
    /// Version 1: <see cref="AmountReceived"/> is decimal major units equal to the payment's whole minor units
    /// divided by ten to the snapshotted <see cref="CurrencyMinorUnitExponent"/>, persisted as numeric(28,9).
    /// </summary>
    public const int CurrentMonetaryRepresentationVersion = 1;

    public const int MaxProviderReferenceLength = 200;
    public const int MaxDescriptionLength = 500;

    private Receipt()
    {
    }

    private Receipt(
        VerifiedSettlementEvidence evidence,
        string series,
        long sequence,
        DateTimeOffset issuedAtUtc,
        DocumentPartySnapshot issuer,
        DocumentPartySnapshot recipient,
        ReceiptIssuancePurpose issuancePurpose,
        Invoice? settledInvoice)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        EnsureSupportedPurpose(issuancePurpose);
        if (evidence.VerifiedAtUtc > issuedAtUtc)
        {
            throw new AggregateStateException("A receipt cannot be issued before its payment was verified.");
        }

        if (!FinancialDocumentMoney.HasSupportedScale(evidence.Amount, evidence.Currency.MinorUnitExponent))
        {
            throw new AggregateStateException("Verified receipt evidence exceeds the currency precision.");
        }

        if (settledInvoice is not null &&
            (settledInvoice.Status != InvoiceStatus.Paid ||
             settledInvoice.SettlementPaymentTransactionId != evidence.PaymentTransactionId ||
             settledInvoice.TenantId != evidence.TenantId ||
             settledInvoice.BillingAccountId != evidence.BillingAccountId ||
             settledInvoice.CurrencyId != evidence.CurrencyId ||
             settledInvoice.GrandTotal != evidence.Amount))
        {
            throw new AggregateStateException("A related invoice must have been settled by the receipt's verified payment.");
        }

        var normalizedSeries = FinancialDocumentNumbers.NormalizeSeries(series);
        TenantId = evidence.TenantId;
        BillingAccountId = evidence.BillingAccountId;
        BillingAccountOwnerType = evidence.BillingAccountOwnerType;
        NumberSeries = normalizedSeries;
        NumberSequence = sequence;
        PublicNumber = FinancialDocumentNumbers.Format(FinancialDocumentType.Receipt, normalizedSeries, sequence);
        IssuedAtUtc = issuedAtUtc;
        VerifiedPaymentAtUtc = evidence.VerifiedAtUtc;
        CurrencyId = evidence.Currency.CurrencyId;
        CurrencyCode = evidence.Currency.CurrencyCode;
        CurrencyMinorUnitExponent = evidence.Currency.MinorUnitExponent;
        AmountReceived = evidence.Amount;
        Issuer = DocumentPartySnapshot.CopyOf(issuer);
        Recipient = DocumentPartySnapshot.CopyOf(recipient);
        SourceType = FinancialDocumentSourceType.PaymentTransaction;
        IssuancePurpose = issuancePurpose;
        PaymentTransactionId = evidence.PaymentTransactionId;
        ProviderReference = Optional(evidence.ProviderReference, MaxProviderReferenceLength, nameof(evidence.ProviderReference));
        RelatedInvoiceId = settledInvoice?.Id;
        DocumentVersion = CurrentDocumentVersion;
        MonetaryRepresentationVersion = CurrentMonetaryRepresentationVersion;
        Description = DescribeCollection(evidence);
    }

    public Guid TenantId { get; private set; }
    public Guid BillingAccountId { get; private set; }
    public BillingAccountOwnerType BillingAccountOwnerType { get; private set; }
    public string PublicNumber { get; private set; } = string.Empty;
    public string NumberSeries { get; private set; } = string.Empty;
    public long NumberSequence { get; private set; }
    public DateTimeOffset IssuedAtUtc { get; private set; }
    public DateTimeOffset VerifiedPaymentAtUtc { get; private set; }
    public Guid CurrencyId { get; private set; }
    public string CurrencyCode { get; private set; } = string.Empty;
    public byte CurrencyMinorUnitExponent { get; private set; }
    public decimal AmountReceived { get; private set; }
    public DocumentPartySnapshot Issuer { get; private set; } = null!;
    public DocumentPartySnapshot Recipient { get; private set; } = null!;
    public FinancialDocumentSourceType SourceType { get; private set; }
    public ReceiptIssuancePurpose IssuancePurpose { get; private set; }
    public Guid PaymentTransactionId { get; private set; }
    public string? ProviderReference { get; private set; }
    public Guid? RelatedInvoiceId { get; private set; }
    public int DocumentVersion { get; private set; }
    public int MonetaryRepresentationVersion { get; private set; }

    /// <summary>Server-derived from the payment intent; never caller-supplied, so it cannot overstate the event.</summary>
    public string Description { get; private set; } = string.Empty;

    public static Receipt IssueForVerifiedPayment(
        VerifiedSettlementEvidence evidence,
        string series,
        long sequence,
        DateTimeOffset issuedAtUtc,
        DocumentPartySnapshot issuer,
        DocumentPartySnapshot recipient,
        ReceiptIssuancePurpose issuancePurpose,
        Invoice? settledInvoice) =>
        new(evidence, series, sequence, issuedAtUtc, issuer, recipient, issuancePurpose, settledInvoice);

    public static void EnsureSupportedPurpose(ReceiptIssuancePurpose issuancePurpose)
    {
        if (issuancePurpose != ReceiptIssuancePurpose.OriginalVerifiedPayment)
        {
            throw new ArgumentOutOfRangeException(
                nameof(issuancePurpose),
                issuancePurpose,
                "Only the original verified-payment receipt purpose is supported.");
        }
    }

    public bool IsEquivalentTo(
        VerifiedSettlementEvidence evidence,
        DocumentPartySnapshot issuer,
        DocumentPartySnapshot recipient,
        ReceiptIssuancePurpose issuancePurpose,
        Guid? relatedInvoiceId) =>
        TenantId == evidence.TenantId &&
        BillingAccountId == evidence.BillingAccountId &&
        BillingAccountOwnerType == evidence.BillingAccountOwnerType &&
        PaymentTransactionId == evidence.PaymentTransactionId &&
        evidence.Currency.Matches(CurrencyId, CurrencyCode, CurrencyMinorUnitExponent) &&
        AmountReceived == evidence.Amount &&
        VerifiedPaymentAtUtc == evidence.VerifiedAtUtc &&
        IssuancePurpose == issuancePurpose &&
        RelatedInvoiceId == relatedInvoiceId &&
        Description == DescribeCollection(evidence) &&
        Issuer.HasSameValues(DocumentPartySnapshot.CopyOf(issuer)) &&
        Recipient.HasSameValues(DocumentPartySnapshot.CopyOf(recipient));

    private static string DescribeCollection(VerifiedSettlementEvidence evidence) =>
        evidence.PaymentIntent switch
        {
            PaymentIntent.WalletTopUp => "Payment received for wallet top-up",
            PaymentIntent.Subscription when evidence.SubscriptionRenewalId.HasValue => "Payment received for subscription renewal",
            PaymentIntent.Subscription => "Payment received for subscription purchase",
            _ => throw new AggregateStateException($"Payment intent '{evidence.PaymentIntent}' is not supported for receipts.")
        };

    private static string? Optional(string? value, int maximumLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        return normalized.Length <= maximumLength
            ? normalized
            : throw new ArgumentException($"{parameterName} must not exceed {maximumLength} characters.", parameterName);
    }
}
