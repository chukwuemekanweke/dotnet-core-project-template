using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListReceipts;

public sealed record ListReceiptsCommand(
    ActorContext ActorContext,
    BillingAccountOwnerType? BillingAccountOwnerType,
    ReceiptSource? Source,
    DateTimeOffset? IssuedFromUtc,
    DateTimeOffset? IssuedToUtc,
    string? Cursor,
    int Limit);
