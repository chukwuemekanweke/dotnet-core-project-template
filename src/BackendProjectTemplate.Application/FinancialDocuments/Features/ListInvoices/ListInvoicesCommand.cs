using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;

public sealed record ListInvoicesCommand(
    ActorContext ActorContext,
    BillingAccountOwnerType? BillingAccountOwnerType,
    InvoiceDisplayStatus? Status,
    DateTimeOffset? IssuedFromUtc,
    DateTimeOffset? IssuedToUtc,
    string? Cursor,
    int Limit);
