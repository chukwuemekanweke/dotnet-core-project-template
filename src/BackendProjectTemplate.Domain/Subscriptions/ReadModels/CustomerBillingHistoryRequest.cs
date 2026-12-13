using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.Subscriptions.ReadModels;

/// <summary>
/// Billing-history ownership context plus the keyset position to continue after: the
/// <c>(CreatedAtUtc, PaymentTransactionId)</c> of the last entry already returned, or nulls for the first page.
/// </summary>
public sealed record CustomerBillingHistoryRequest(
    Guid TenantId,
    BillingAccountOwnerType BillingAccountOwnerType,
    Guid StakeholderId,
    DateTimeOffset? CursorCreatedAtUtc,
    Guid? CursorPaymentTransactionId,
    int Limit);
