using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;

namespace BackendProjectTemplate.Application.FinancialDocuments.Sources;

/// <summary>
/// The identifiers a caller claims for an invoice source. They are only lookup keys: every relationship is
/// re-proven from persisted records by <see cref="InvoiceSourceVerifier"/>.
/// </summary>
public sealed record InvoiceSourceRequest(
    Guid TenantId,
    Guid BillingAccountId,
    Guid CurrencyId,
    FinancialDocumentSourceType SourceType,
    Guid? SubscriptionPurchaseId,
    string? ExternalSourceId,
    Guid? SubscriptionRenewalId = null)
{
    public static InvoiceSourceRequest For(Invoice invoice) =>
        new(
            invoice.TenantId,
            invoice.BillingAccountId,
            invoice.CurrencyId,
            invoice.SourceType,
            invoice.SubscriptionPurchaseId,
            invoice.ExternalSourceId,
            invoice.SubscriptionRenewalId);
}
