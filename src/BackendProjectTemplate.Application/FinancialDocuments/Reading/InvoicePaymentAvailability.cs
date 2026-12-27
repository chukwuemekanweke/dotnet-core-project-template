namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>
/// Why an invoice can or cannot be paid by the customer right now. No value currently means "payable": customer-initiated
/// invoice payment is not supported by the existing payment lifecycle (see <see cref="InvoicePaymentAvailabilityRules"/>).
/// </summary>
public enum InvoicePaymentAvailability
{
    /// <summary>A draft is not an invoice yet.</summary>
    NotIssued = 1,

    /// <summary>Settled in full by verified payment evidence.</summary>
    Paid = 2,

    /// <summary>The obligation was cancelled; a void invoice is never payable.</summary>
    Void = 3,

    /// <summary>A verified payment exists and the automatic settlement workflow has not recorded it yet.</summary>
    SettlementPending = 4,

    /// <summary>A collection attempt is in flight or its provider outcome is still being reconciled.</summary>
    PaymentInProgress = 5,

    /// <summary>The obligation is collected automatically from the saved payment method; the next attempt is scheduled.</summary>
    AutomaticCollection = 6,

    /// <summary>Automatic collection is paused because no usable saved payment authorization exists.</summary>
    PaymentMethodRequired = 7,

    /// <summary>Collection ended unpaid (exhausted or cancelled); the obligation can no longer be paid.</summary>
    CollectionEnded = 8,

    /// <summary>The invoice source has no supported payment path.</summary>
    NotSupported = 9,

    /// <summary>The persisted invoice or renewal state is unknown; fail safe and investigate.</summary>
    UnexpectedState = 10
}
