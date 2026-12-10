using BackendProjectTemplate.Domain.Common.Entities;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Entities;

public sealed class Receipt : Entity, IAggregateRoot
{
    public const int CurrentDocumentVersion = 1;
    public const int MaxProviderReferenceLength = 200;
    public const int MaxDescriptionLength = 500;

    private Receipt()
    {
    }

    private Receipt(
        Guid tenantId,
        Guid billingAccountId,
        BillingAccountOwnerType billingAccountOwnerType,
        string series,
        long sequence,
        DateTimeOffset issuedAtUtc,
        VerifiedSettlementEvidence evidence,
        string currencyCode,
        byte currencyMinorUnitExponent,
        DocumentPartySnapshot issuer,
        DocumentPartySnapshot recipient,
        FinancialDocumentSourceType sourceType,
        string sourceIdentity,
        string issuancePurpose,
        Guid? relatedInvoiceId,
        string description)
    {
        if (tenantId == Guid.Empty || billingAccountId == Guid.Empty || evidence.TenantId != tenantId)
        {
            throw new AggregateStateException("Receipt ownership does not match verified settlement evidence.");
        }

        if (sourceType != FinancialDocumentSourceType.PaymentTransaction)
        {
            throw new AggregateStateException("BE-DOC-01 receipts support verified payment transaction sources only.");
        }

        if (evidence.Amount <= 0 || evidence.CurrencyId == Guid.Empty)
        {
            throw new AggregateStateException("Verified receipt evidence has an invalid amount or currency.");
        }

        var normalizedSource = Required(sourceIdentity, 100, nameof(sourceIdentity));
        if (!string.Equals(normalizedSource, evidence.PaymentTransactionId.ToString("N"), StringComparison.OrdinalIgnoreCase))
        {
            throw new AggregateStateException("Receipt source identity does not match its verified payment transaction.");
        }

        TenantId = tenantId;
        BillingAccountId = billingAccountId;
        BillingAccountOwnerType = billingAccountOwnerType;
        NumberSeries = FinancialDocumentNumbers.NormalizeSeries(series);
        NumberSequence = sequence;
        PublicNumber = FinancialDocumentNumbers.Format(FinancialDocumentType.Receipt, NumberSeries, sequence);
        IssuedAtUtc = issuedAtUtc;
        VerifiedPaymentAtUtc = evidence.VerifiedAtUtc;
        CurrencyId = evidence.CurrencyId;
        CurrencyCode = Required(currencyCode, 3, nameof(currencyCode)).ToUpperInvariant();
        FinancialDocumentMoney.ValidateCurrencyExponent(currencyMinorUnitExponent);
        if (!FinancialDocumentMoney.HasSupportedScale(evidence.Amount, currencyMinorUnitExponent))
        {
            throw new AggregateStateException("Verified receipt evidence exceeds the currency precision.");
        }

        CurrencyMinorUnitExponent = currencyMinorUnitExponent;
        AmountReceived = evidence.Amount;
        Issuer = DocumentPartySnapshot.CopyOf(issuer);
        Recipient = DocumentPartySnapshot.CopyOf(recipient);
        SourceType = sourceType;
        SourceIdentity = normalizedSource;
        IssuancePurpose = Required(issuancePurpose, 50, nameof(issuancePurpose)).ToUpperInvariant();
        PaymentTransactionId = evidence.PaymentTransactionId;
        ProviderReference = Optional(evidence.ProviderReference, MaxProviderReferenceLength, nameof(evidence.ProviderReference));
        RelatedInvoiceId = relatedInvoiceId;
        DocumentVersion = CurrentDocumentVersion;
        Description = Required(description, MaxDescriptionLength, nameof(description));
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
    public string SourceIdentity { get; private set; } = string.Empty;
    public string IssuancePurpose { get; private set; } = string.Empty;
    public Guid PaymentTransactionId { get; private set; }
    public string? ProviderReference { get; private set; }
    public Guid? RelatedInvoiceId { get; private set; }
    public int DocumentVersion { get; private set; }
    public string Description { get; private set; } = string.Empty;

    public static Receipt IssueFromVerifiedPayment(
        Guid tenantId,
        Guid billingAccountId,
        BillingAccountOwnerType billingAccountOwnerType,
        string series,
        long sequence,
        DateTimeOffset issuedAtUtc,
        VerifiedSettlementEvidence evidence,
        string currencyCode,
        byte currencyMinorUnitExponent,
        DocumentPartySnapshot issuer,
        DocumentPartySnapshot recipient,
        string issuancePurpose,
        Guid? relatedInvoiceId,
        string description) =>
        new(
            tenantId,
            billingAccountId,
            billingAccountOwnerType,
            series,
            sequence,
            issuedAtUtc,
            evidence,
            currencyCode,
            currencyMinorUnitExponent,
            issuer,
            recipient,
            FinancialDocumentSourceType.PaymentTransaction,
            evidence.PaymentTransactionId.ToString("N"),
            issuancePurpose,
            relatedInvoiceId,
            description);

    public bool IsEquivalentTo(
        Guid billingAccountId,
        BillingAccountOwnerType billingAccountOwnerType,
        VerifiedSettlementEvidence evidence,
        DocumentPartySnapshot issuer,
        DocumentPartySnapshot recipient,
        Guid? relatedInvoiceId,
        string description) =>
        BillingAccountId == billingAccountId &&
        BillingAccountOwnerType == billingAccountOwnerType &&
        PaymentTransactionId == evidence.PaymentTransactionId &&
        CurrencyId == evidence.CurrencyId &&
        AmountReceived == evidence.Amount &&
        RelatedInvoiceId == relatedInvoiceId &&
        Issuer.HasSameValues(issuer) &&
        Recipient.HasSameValues(recipient) &&
        Description == Required(description, MaxDescriptionLength, nameof(description));

    private static string Required(string value, int maximumLength, string parameterName)
    {
        var normalized = value.Trim();
        return !string.IsNullOrWhiteSpace(normalized) && normalized.Length <= maximumLength
            ? normalized
            : throw new ArgumentException($"{parameterName} is required and must not exceed {maximumLength} characters.", parameterName);
    }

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
