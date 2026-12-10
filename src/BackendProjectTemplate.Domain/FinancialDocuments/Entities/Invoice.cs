using BackendProjectTemplate.Domain.Common.Entities;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Entities;

public sealed class Invoice : Entity, IAggregateRoot
{
    public const int CurrentDocumentVersion = 1;
    public const int CurrentMonetaryRepresentationVersion = 1;
    public const int MaxCurrencyCodeLength = 3;
    public const int MaxVoidReasonLength = 500;

    private readonly List<InvoiceLine> _lines = [];

    private Invoice()
    {
    }

    private Invoice(
        Guid tenantId,
        Guid billingAccountId,
        BillingAccountOwnerType billingAccountOwnerType,
        Guid currencyId,
        string currencyCode,
        byte currencyMinorUnitExponent,
        FinancialDocumentSourceType sourceType,
        Guid? subscriptionPurchaseId,
        Guid? paymentTransactionId,
        Guid? walletTransactionId,
        string? externalSourceId)
    {
        ValidateIdentity(tenantId, billingAccountId, currencyId, currencyCode, currencyMinorUnitExponent);
        ValidateSource(sourceType, subscriptionPurchaseId, paymentTransactionId, walletTransactionId, externalSourceId);

        TenantId = tenantId;
        BillingAccountId = billingAccountId;
        BillingAccountOwnerType = billingAccountOwnerType;
        CurrencyId = currencyId;
        CurrencyCode = currencyCode.Trim().ToUpperInvariant();
        CurrencyMinorUnitExponent = currencyMinorUnitExponent;
        SourceType = sourceType;
        SubscriptionPurchaseId = subscriptionPurchaseId;
        PaymentTransactionId = paymentTransactionId;
        WalletTransactionId = walletTransactionId;
        ExternalSourceId = string.IsNullOrWhiteSpace(externalSourceId) ? null : externalSourceId.Trim();
        Status = InvoiceStatus.Draft;
        DocumentVersion = CurrentDocumentVersion;
        MonetaryRepresentationVersion = CurrentMonetaryRepresentationVersion;
    }

    public Guid TenantId { get; private set; }
    public Guid BillingAccountId { get; private set; }
    public BillingAccountOwnerType BillingAccountOwnerType { get; private set; }
    public string? PublicNumber { get; private set; }
    public string? NumberSeries { get; private set; }
    public long? NumberSequence { get; private set; }
    public int DocumentVersion { get; private set; }
    public int MonetaryRepresentationVersion { get; private set; }
    public InvoiceStatus Status { get; private set; }
    public FinancialDocumentSourceType SourceType { get; private set; }
    public Guid? SubscriptionPurchaseId { get; private set; }
    public Guid? PaymentTransactionId { get; private set; }
    public Guid? SettlementPaymentTransactionId { get; private set; }
    public Guid? WalletTransactionId { get; private set; }
    public string? ExternalSourceId { get; private set; }
    public DocumentPartySnapshot? Issuer { get; private set; }
    public DocumentPartySnapshot? Recipient { get; private set; }
    public Guid CurrencyId { get; private set; }
    public string CurrencyCode { get; private set; } = string.Empty;
    public byte CurrencyMinorUnitExponent { get; private set; }
    public long SubtotalMinorUnits { get; private set; }
    public long TotalDiscountMinorUnits { get; private set; }
    public long TaxMinorUnits { get; private set; }
    public long GrandTotalMinorUnits { get; private set; }
    public DateTimeOffset? IssuedAtUtc { get; private set; }
    public DateTimeOffset? DueAtUtc { get; private set; }
    public DateTimeOffset? PaidAtUtc { get; private set; }
    public DateTimeOffset? VoidedAtUtc { get; private set; }
    public DateTimeOffset? LastStatusTransitionAtUtc { get; private set; }
    public string? VoidReason { get; private set; }
    public string? VoidedBy { get; private set; }
    public uint RowVersion { get; private set; }
    public IReadOnlyCollection<InvoiceLine> Lines => _lines.AsReadOnly();

    public static Invoice CreateDraft(
        Guid tenantId,
        Guid billingAccountId,
        BillingAccountOwnerType billingAccountOwnerType,
        Guid currencyId,
        string currencyCode,
        byte currencyMinorUnitExponent,
        FinancialDocumentSourceType sourceType,
        Guid? subscriptionPurchaseId = null,
        Guid? paymentTransactionId = null,
        Guid? walletTransactionId = null,
        string? externalSourceId = null) =>
        new(
            tenantId,
            billingAccountId,
            billingAccountOwnerType,
            currencyId,
            currencyCode,
            currencyMinorUnitExponent,
            sourceType,
            subscriptionPurchaseId,
            paymentTransactionId,
            walletTransactionId,
            externalSourceId);

    public void SetParties(DocumentPartySnapshot issuer, DocumentPartySnapshot recipient)
    {
        EnsureDraft();
        Issuer = DocumentPartySnapshot.CopyOf(issuer);
        Recipient = DocumentPartySnapshot.CopyOf(recipient);
    }

    public Guid AddLine(
        string description,
        decimal quantity,
        long unitAmountMinorUnits,
        long discountMinorUnits,
        TaxSnapshot tax)
    {
        EnsureDraft();
        var sequence = _lines.Count == 0 ? 1 : checked(_lines.Max(item => item.Sequence) + 1);
        var line = InvoiceLine.Create(sequence, description, quantity, unitAmountMinorUnits, discountMinorUnits, tax);
        _lines.Add(line);
        RecalculateTotals();
        return line.Id;
    }

    public void RemoveLine(Guid lineId)
    {
        EnsureDraft();
        var line = _lines.SingleOrDefault(candidate => candidate.Id == lineId)
            ?? throw new ArgumentException($"Invoice line '{lineId}' was not found.", nameof(lineId));
        _lines.Remove(line);
        RecalculateTotals();
    }

    public void Issue(string series, long sequence, DateTimeOffset issuedAtUtc, DateTimeOffset? dueAtUtc)
    {
        EnsureDraft();
        if (Issuer is null || Recipient is null)
        {
            throw new AggregateStateException($"Invoice '{Id}' requires issuer and recipient snapshots before issuance.");
        }

        if (_lines.Count == 0 || GrandTotalMinorUnits <= 0)
        {
            throw new AggregateStateException($"Invoice '{Id}' requires at least one positive line before issuance.");
        }

        if (dueAtUtc.HasValue && dueAtUtc.Value < issuedAtUtc)
        {
            throw new AggregateStateException("Invoice due date cannot precede its issuance date.");
        }

        NumberSeries = FinancialDocumentNumbers.NormalizeSeries(series);
        NumberSequence = sequence;
        PublicNumber = FinancialDocumentNumbers.Format(FinancialDocumentType.Invoice, NumberSeries, sequence);
        IssuedAtUtc = issuedAtUtc;
        DueAtUtc = dueAtUtc;
        TransitionTo(InvoiceStatus.Issued, issuedAtUtc);
    }

    public bool MarkOverdue(DateTimeOffset evaluatedAtUtc)
    {
        if (Status == InvoiceStatus.Overdue)
        {
            return false;
        }

        if (Status != InvoiceStatus.Issued || !DueAtUtc.HasValue || evaluatedAtUtc <= DueAtUtc.Value)
        {
            throw new AggregateStateException($"Invoice '{Id}' is not eligible to become overdue.");
        }

        TransitionTo(InvoiceStatus.Overdue, evaluatedAtUtc);
        return true;
    }

    public bool RecordFullSettlement(VerifiedSettlementEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (Status == InvoiceStatus.Paid && SettlementPaymentTransactionId == evidence.PaymentTransactionId)
        {
            return false;
        }

        if (Status is not (InvoiceStatus.Issued or InvoiceStatus.Overdue))
        {
            throw new AggregateStateException($"Invoice '{Id}' cannot be paid from status '{Status}'.");
        }

        if (evidence.TenantId != TenantId || evidence.CurrencyId != CurrencyId || evidence.AmountMinorUnits != GrandTotalMinorUnits)
        {
            throw new AggregateStateException($"Settlement evidence does not match invoice '{Id}'.");
        }

        if (PaymentTransactionId.HasValue && PaymentTransactionId.Value != evidence.PaymentTransactionId)
        {
            throw new AggregateStateException($"Settlement payment does not match invoice '{Id}' source.");
        }

        SettlementPaymentTransactionId = evidence.PaymentTransactionId;
        PaidAtUtc = evidence.VerifiedAtUtc;
        TransitionTo(InvoiceStatus.Paid, evidence.VerifiedAtUtc);
        return true;
    }

    public bool Void(string reason, string actorId, DateTimeOffset voidedAtUtc)
    {
        if (Status == InvoiceStatus.Void)
        {
            return false;
        }

        if (Status == InvoiceStatus.Paid)
        {
            throw new AggregateStateException("A paid invoice cannot be voided; use a future reversal or credit-note process.");
        }

        if (Status is not (InvoiceStatus.Draft or InvoiceStatus.Issued or InvoiceStatus.Overdue))
        {
            throw new AggregateStateException($"Invoice '{Id}' cannot be voided from status '{Status}'.");
        }

        var normalizedReason = reason.Trim();
        var normalizedActor = actorId.Trim();
        if (string.IsNullOrWhiteSpace(normalizedReason) || normalizedReason.Length > MaxVoidReasonLength)
        {
            throw new ArgumentException($"Void reason is required and must not exceed {MaxVoidReasonLength} characters.", nameof(reason));
        }

        if (string.IsNullOrWhiteSpace(normalizedActor))
        {
            throw new ArgumentException("Void actor is required.", nameof(actorId));
        }

        VoidReason = normalizedReason;
        VoidedBy = normalizedActor;
        VoidedAtUtc = voidedAtUtc;
        TransitionTo(InvoiceStatus.Void, voidedAtUtc);
        return true;
    }

    private void EnsureDraft()
    {
        if (Status != InvoiceStatus.Draft)
        {
            throw new AggregateStateException($"Invoice '{Id}' is immutable after leaving Draft.");
        }
    }

    private void RecalculateTotals()
    {
        SubtotalMinorUnits = Sum(_lines.Select(line => line.SubtotalMinorUnits));
        TotalDiscountMinorUnits = Sum(_lines.Select(line => line.DiscountMinorUnits));
        TaxMinorUnits = Sum(_lines.Select(line => line.TaxMinorUnits));
        GrandTotalMinorUnits = Sum(_lines.Select(line => line.TotalMinorUnits));
    }

    private void TransitionTo(InvoiceStatus status, DateTimeOffset atUtc)
    {
        Status = status;
        LastStatusTransitionAtUtc = atUtc;
    }

    private static long Sum(IEnumerable<long> values)
    {
        var total = 0L;
        foreach (var value in values)
        {
            total = checked(total + value);
        }

        return total;
    }

    private static void ValidateIdentity(Guid tenantId, Guid billingAccountId, Guid currencyId, string currencyCode, byte exponent)
    {
        if (tenantId == Guid.Empty || billingAccountId == Guid.Empty || currencyId == Guid.Empty)
        {
            throw new ArgumentException("Tenant, billing account, and currency ids are required.");
        }

        if (string.IsNullOrWhiteSpace(currencyCode) || currencyCode.Trim().Length is < 3 or > MaxCurrencyCodeLength)
        {
            throw new ArgumentException("A three-character currency code snapshot is required.", nameof(currencyCode));
        }

        if (exponent > 9)
        {
            throw new ArgumentOutOfRangeException(nameof(exponent));
        }
    }

    private static void ValidateSource(
        FinancialDocumentSourceType sourceType,
        Guid? subscriptionPurchaseId,
        Guid? paymentTransactionId,
        Guid? walletTransactionId,
        string? externalSourceId)
    {
        if (!Enum.IsDefined(sourceType))
        {
            throw new ArgumentOutOfRangeException(nameof(sourceType));
        }

        var matches = sourceType switch
        {
            FinancialDocumentSourceType.SubscriptionPurchase => subscriptionPurchaseId.HasValue && !paymentTransactionId.HasValue && !walletTransactionId.HasValue && string.IsNullOrWhiteSpace(externalSourceId),
            FinancialDocumentSourceType.PaymentTransaction => paymentTransactionId.HasValue && !subscriptionPurchaseId.HasValue && !walletTransactionId.HasValue && string.IsNullOrWhiteSpace(externalSourceId),
            FinancialDocumentSourceType.WalletFunding => walletTransactionId.HasValue && paymentTransactionId.HasValue && !subscriptionPurchaseId.HasValue && string.IsNullOrWhiteSpace(externalSourceId),
            FinancialDocumentSourceType.ExternalBusinessOperation => !string.IsNullOrWhiteSpace(externalSourceId) && !subscriptionPurchaseId.HasValue && !paymentTransactionId.HasValue && !walletTransactionId.HasValue,
            _ => false
        };
        if (!matches)
        {
            throw new ArgumentException("Exactly the source reference applicable to the selected source type is required.");
        }
    }
}
