using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminReceipts;

public sealed record ListAdminReceiptsCommand(
    string? Number,
    Guid? TenantId,
    Guid? BillingAccountId,
    Guid? StakeholderId,
    string? Customer,
    ReceiptSource? Source,
    string? CurrencyCode,
    DateTimeOffset? IssuedFromUtc,
    DateTimeOffset? IssuedToUtc,
    DateTimeOffset? PaidFromUtc,
    DateTimeOffset? PaidToUtc,
    ReceiptSortField SortBy,
    FinancialDocumentSortDirection SortDirection,
    string? Cursor,
    int Limit);
