using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Entities;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Entities;

/// <summary>
/// A persisted request for payment. Timestamps distinguish financial events from document state changes:
/// <see cref="IssuedAtUtc"/> is when the document was issued; <see cref="DueAtUtc"/> is never before issuance unless the
/// invoice is issued retrospectively for an obligation already settled by verified evidence (it then keeps the
/// obligation's original deadline and is settled in the same transaction);
/// <see cref="PaidAtUtc"/> is the verified collection instant of the settling payment (the financial event, which
/// may precede issuance because a subscription invoice documents an already-collected purchase);
/// <see cref="VoidedAtUtc"/> is when the void was recorded; and <see cref="LastStatusTransitionAtUtc"/> is when
/// the latest state change was recorded. State-change instants never regress.
/// </summary>
public sealed class Invoice : Entity, IAggregateRoot
{
    public const int CurrentDocumentVersion = 1;
    public const int CurrentMonetaryRepresentationVersion = 1;
    public const int MaxCurrencyCodeLength = 3;
    public const int MaxVoidReasonLength = 500;
    public const int MaxVoidedByLength = 200;
    public const int MaxExternalSourceIdLength = InvoiceSourceAttribution.MaxExternalSourceIdLength;

    private readonly List<InvoiceLine> _lines = [];

    private Invoice()
    {
    }

    private Invoice(InvoiceSourceAttribution source, FinancialDocumentCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(currency);
        if (source.RequiredCurrencyId.HasValue && source.RequiredCurrencyId.Value != currency.CurrencyId)
        {
            throw new AggregateStateException("Invoice currency does not match the currency fixed by its source.");
        }

        TenantId = source.TenantId;
        BillingAccountId = source.BillingAccountId;
        BillingAccountOwnerType = source.BillingAccountOwnerType;
        SourceType = source.SourceType;
        SubscriptionPurchaseId = source.SubscriptionPurchaseId;
        SubscriptionRenewalId = source.SubscriptionRenewalId;
        SourcePaymentTransactionId = source.SourcePaymentTransactionId;
        ExternalSourceId = source.ExternalSourceId;
        CurrencyId = currency.CurrencyId;
        CurrencyCode = currency.CurrencyCode;
        CurrencyMinorUnitExponent = currency.MinorUnitExponent;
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
    public Guid? SubscriptionRenewalId { get; private set; }

    /// <summary>The payment that the source commits to; the only payment that may settle a subscription invoice.</summary>
    public Guid? SourcePaymentTransactionId { get; private set; }

    /// <summary>The verified payment that settled the invoice; unique per tenant across all invoices.</summary>
    public Guid? SettlementPaymentTransactionId { get; private set; }

    public string? ExternalSourceId { get; private set; }
    public DocumentPartySnapshot? Issuer { get; private set; }
    public DocumentPartySnapshot? Recipient { get; private set; }
    public Guid CurrencyId { get; private set; }
    public string CurrencyCode { get; private set; } = string.Empty;
    public byte CurrencyMinorUnitExponent { get; private set; }
    public decimal Subtotal { get; private set; }
    public decimal TotalDiscount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal GrandTotal { get; private set; }
    public DateTimeOffset? IssuedAtUtc { get; private set; }
    public DateTimeOffset? DueAtUtc { get; private set; }
    public DateTimeOffset? PaidAtUtc { get; private set; }
    public DateTimeOffset? VoidedAtUtc { get; private set; }
    public DateTimeOffset? LastStatusTransitionAtUtc { get; private set; }
    public string? VoidReason { get; private set; }
    public string? VoidedBy { get; private set; }
    public uint RowVersion { get; private set; }
    public IReadOnlyCollection<InvoiceLine> Lines => _lines.AsReadOnly();

    public static Invoice CreateDraft(InvoiceSourceAttribution source, FinancialDocumentCurrency currency) =>
        new(source, currency);

    public void SetParties(DocumentPartySnapshot issuer, DocumentPartySnapshot recipient)
    {
        EnsureDraft();
        Issuer = DocumentPartySnapshot.CopyOf(issuer);
        Recipient = DocumentPartySnapshot.CopyOf(recipient);
    }

    /// <summary>Adds a line atomically: if the line or the resulting totals are invalid, the draft is unchanged.</summary>
    public Guid AddLine(
        string description,
        decimal quantity,
        decimal unitAmount,
        decimal discount,
        TaxSnapshot tax)
    {
        EnsureDraft();
        var sequence = _lines.Count == 0 ? 1 : checked(_lines.Max(item => item.Sequence) + 1);
        var line = InvoiceLine.Create(
            sequence,
            description,
            quantity,
            unitAmount,
            discount,
            CurrencyMinorUnitExponent,
            tax);
        var totals = CalculateTotals([.. _lines, line]);
        _lines.Add(line);
        ApplyTotals(totals);
        return line.Id;
    }

    public void RemoveLine(Guid lineId)
    {
        EnsureDraft();
        var line = _lines.SingleOrDefault(candidate => candidate.Id == lineId)
            ?? throw new ArgumentException($"Invoice line '{lineId}' was not found.", nameof(lineId));
        var totals = CalculateTotals(_lines.Where(candidate => candidate.Id != lineId));
        _lines.Remove(line);
        ApplyTotals(totals);
    }

    /// <summary>
    /// Validates everything issuance requires except the number, so callers can reject an invalid draft, source or
    /// currency before allocating a public document number. <paramref name="retrospectiveSettlement"/> is the verified
    /// payment the caller will settle the invoice with in the same transaction; only then may the due date be past.
    /// </summary>
    public void EnsureIssuable(
        InvoiceSourceAttribution source,
        FinancialDocumentCurrency currency,
        DateTimeOffset issuedAtUtc,
        DateTimeOffset? dueAtUtc,
        VerifiedSettlementEvidence? retrospectiveSettlement = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(currency);
        EnsureDraft();
        if (Issuer is null || Recipient is null)
        {
            throw new AggregateStateException($"Invoice '{Id}' requires issuer and recipient snapshots before issuance.");
        }

        if (_lines.Count == 0 || GrandTotal <= 0)
        {
            throw new AggregateStateException($"Invoice '{Id}' requires at least one positive line before issuance.");
        }

        // Retrospective issuance keeps the obligation's original deadline, but only for an obligation that verified
        // evidence has already settled; an unpaid invoice can never be issued already past due.
        if (dueAtUtc.HasValue && dueAtUtc.Value < issuedAtUtc && retrospectiveSettlement is null)
        {
            throw new AggregateStateException(
                "Invoice due date cannot precede its issuance date unless the invoice is issued for a verified settlement.");
        }

        if (retrospectiveSettlement is not null)
        {
            EnsureEvidenceMatches(retrospectiveSettlement);
            if (retrospectiveSettlement.VerifiedAtUtc > issuedAtUtc)
            {
                throw new AggregateStateException("An invoice cannot be issued as settled before its payment was verified.");
            }
        }

        if (!currency.Matches(CurrencyId, CurrencyCode, CurrencyMinorUnitExponent))
        {
            throw new AggregateStateException($"Invoice '{Id}' currency snapshot no longer matches reference data.");
        }

        if (source.TenantId != TenantId ||
            source.BillingAccountId != BillingAccountId ||
            source.BillingAccountOwnerType != BillingAccountOwnerType ||
            source.SourceType != SourceType ||
            source.SubscriptionPurchaseId != SubscriptionPurchaseId ||
            source.SubscriptionRenewalId != SubscriptionRenewalId ||
            source.SourcePaymentTransactionId != SourcePaymentTransactionId ||
            !string.Equals(source.ExternalSourceId, ExternalSourceId, StringComparison.Ordinal) ||
            (source.RequiredCurrencyId.HasValue && source.RequiredCurrencyId.Value != CurrencyId))
        {
            throw new AggregateStateException($"Invoice '{Id}' source no longer matches its verified attribution.");
        }

        if (source.AgreedAmount.HasValue && source.AgreedAmount.Value != GrandTotal)
        {
            throw new AggregateStateException(
                $"Invoice '{Id}' total must equal the agreed source amount {source.AgreedAmount.Value}.");
        }
    }

    public void Issue(
        InvoiceSourceAttribution source,
        FinancialDocumentCurrency currency,
        string series,
        long sequence,
        DateTimeOffset issuedAtUtc,
        DateTimeOffset? dueAtUtc,
        VerifiedSettlementEvidence? retrospectiveSettlement = null)
    {
        EnsureIssuable(source, currency, issuedAtUtc, dueAtUtc, retrospectiveSettlement);
        var normalizedSeries = FinancialDocumentNumbers.NormalizeSeries(series);
        var publicNumber = FinancialDocumentNumbers.Format(FinancialDocumentType.Invoice, normalizedSeries, sequence);
        NumberSeries = normalizedSeries;
        NumberSequence = sequence;
        PublicNumber = publicNumber;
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

        EnsureNotBeforeLastTransition(evaluatedAtUtc);
        TransitionTo(InvoiceStatus.Overdue, evaluatedAtUtc);
        return true;
    }

    /// <summary>
    /// Settles the full amount with verified evidence. A purchase invoice accepts only the payment its purchase committed
    /// to; a renewal invoice accepts only a payment attached to one of its renewal's attempts. Tenant, BillingAccount,
    /// source, currency (id, code and exponent) and exact amount must all match. External-operation invoices have no
    /// trusted payment binding and cannot be settled.
    /// </summary>
    public bool RecordFullSettlement(VerifiedSettlementEvidence evidence, DateTimeOffset recordedAtUtc)
    {
        if (IsSettledBy(evidence))
        {
            return false;
        }

        EnsureSettleableBy(evidence, recordedAtUtc);
        SettlementPaymentTransactionId = evidence.PaymentTransactionId;
        PaidAtUtc = evidence.VerifiedAtUtc;
        TransitionTo(InvoiceStatus.Paid, recordedAtUtc);
        return true;
    }

    public bool IsSettledBy(VerifiedSettlementEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        return Status == InvoiceStatus.Paid && SettlementPaymentTransactionId == evidence.PaymentTransactionId;
    }

    /// <summary>Validates a settlement without changing the invoice; succeeds when it is already settled by the same payment.</summary>
    public void EnsureSettleableBy(VerifiedSettlementEvidence evidence, DateTimeOffset recordedAtUtc)
    {
        if (IsSettledBy(evidence))
        {
            return;
        }

        if (Status == InvoiceStatus.Paid)
        {
            throw new InvoiceSettlementConflictException($"Invoice '{Id}' was already settled by another payment.");
        }

        if (Status is not (InvoiceStatus.Issued or InvoiceStatus.Overdue))
        {
            throw new AggregateStateException($"Invoice '{Id}' cannot be paid from status '{Status}'.");
        }

        EnsureEvidenceMatches(evidence);
        if (evidence.VerifiedAtUtc > recordedAtUtc)
        {
            throw new AggregateStateException("A settlement cannot be recorded before its payment was verified.");
        }

        EnsureNotBeforeLastTransition(recordedAtUtc);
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

        var normalizedReason = reason?.Trim();
        var normalizedActor = actorId?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedReason) || normalizedReason.Length > MaxVoidReasonLength)
        {
            throw new ArgumentException($"Void reason is required and must not exceed {MaxVoidReasonLength} characters.", nameof(reason));
        }

        if (string.IsNullOrWhiteSpace(normalizedActor) || normalizedActor.Length > MaxVoidedByLength)
        {
            throw new ArgumentException($"Void actor is required and must not exceed {MaxVoidedByLength} characters.", nameof(actorId));
        }

        EnsureNotBeforeLastTransition(voidedAtUtc);
        VoidReason = normalizedReason;
        VoidedBy = normalizedActor;
        VoidedAtUtc = voidedAtUtc;
        TransitionTo(InvoiceStatus.Void, voidedAtUtc);
        return true;
    }

    /// <summary>
    /// The evidence must settle this invoice's own source: the purchase's committed payment, or a payment attempt of the
    /// attributed renewal, with the same tenant, BillingAccount, currency snapshot and exact full amount.
    /// </summary>
    private void EnsureEvidenceMatches(VerifiedSettlementEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (SourceType is not (FinancialDocumentSourceType.SubscriptionPurchase or FinancialDocumentSourceType.SubscriptionRenewal))
        {
            throw new AggregateStateException($"Invoice '{Id}' has no payment binding that verified evidence can settle.");
        }

        var matchesPurchase = SourceType == FinancialDocumentSourceType.SubscriptionPurchase &&
            SourcePaymentTransactionId.HasValue &&
            evidence.PaymentTransactionId == SourcePaymentTransactionId.Value &&
            evidence.SubscriptionPurchaseId == SubscriptionPurchaseId;
        var matchesRenewal = SourceType == FinancialDocumentSourceType.SubscriptionRenewal &&
            evidence.SubscriptionRenewalId.HasValue &&
            evidence.SubscriptionRenewalId == SubscriptionRenewalId;
        if (evidence.PaymentIntent != PaymentIntent.Subscription || (!matchesPurchase && !matchesRenewal))
        {
            throw new AggregateStateException($"Settlement payment does not belong to invoice '{Id}' source.");
        }

        if (evidence.TenantId != TenantId ||
            evidence.BillingAccountId != BillingAccountId ||
            !evidence.Currency.Matches(CurrencyId, CurrencyCode, CurrencyMinorUnitExponent) ||
            evidence.Amount != GrandTotal)
        {
            throw new AggregateStateException($"Settlement evidence does not match invoice '{Id}'.");
        }
    }

    private void EnsureDraft()
    {
        if (Status != InvoiceStatus.Draft)
        {
            throw new AggregateStateException($"Invoice '{Id}' is immutable after leaving Draft.");
        }
    }

    private void EnsureNotBeforeLastTransition(DateTimeOffset atUtc)
    {
        if (LastStatusTransitionAtUtc.HasValue && atUtc < LastStatusTransitionAtUtc.Value)
        {
            throw new AggregateStateException($"Invoice '{Id}' state changes cannot be recorded before its previous transition.");
        }
    }

    private void ApplyTotals((decimal Subtotal, decimal Discount, decimal Tax, decimal Total) totals)
    {
        Subtotal = totals.Subtotal;
        TotalDiscount = totals.Discount;
        TaxAmount = totals.Tax;
        GrandTotal = totals.Total;
    }

    private void TransitionTo(InvoiceStatus status, DateTimeOffset atUtc)
    {
        Status = status;
        LastStatusTransitionAtUtc = atUtc;
    }

    private static (decimal Subtotal, decimal Discount, decimal Tax, decimal Total) CalculateTotals(IEnumerable<InvoiceLine> lines)
    {
        decimal subtotal = 0, discount = 0, tax = 0, total = 0;
        foreach (var line in lines)
        {
            subtotal = FinancialDocumentMoney.Add(subtotal, line.Subtotal, nameof(Subtotal));
            discount = FinancialDocumentMoney.Add(discount, line.Discount, nameof(TotalDiscount));
            tax = FinancialDocumentMoney.Add(tax, line.TaxAmount, nameof(TaxAmount));
            total = FinancialDocumentMoney.Add(total, line.Total, nameof(GrandTotal));
        }

        return (subtotal, discount, tax, total);
    }
}
