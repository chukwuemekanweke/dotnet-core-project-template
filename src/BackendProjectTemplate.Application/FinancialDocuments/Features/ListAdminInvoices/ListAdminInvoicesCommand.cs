using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminInvoices;

public sealed record ListAdminInvoicesCommand(
    InvoiceDisplayStatus? Status,
    bool? Overdue,
    string? Number,
    Guid? TenantId,
    Guid? BillingAccountId,
    Guid? StakeholderId,
    string? Customer,
    FinancialDocumentSourceType? SourceType,
    string? CurrencyCode,
    DateTimeOffset? IssuedFromUtc,
    DateTimeOffset? IssuedToUtc,
    DateTimeOffset? DueFromUtc,
    DateTimeOffset? DueToUtc,
    DateTimeOffset? PaidFromUtc,
    DateTimeOffset? PaidToUtc,
    InvoiceSortField SortBy,
    FinancialDocumentSortDirection SortDirection,
    string? Cursor,
    int Limit);
