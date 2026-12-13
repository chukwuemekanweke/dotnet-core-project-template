using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListReceipts;

public sealed class ListReceiptsHandler(IFinancialDocumentReadModelRepository readModelRepository)
{
    public async Task<ListReceiptsResponse> HandleAsync(ListReceiptsCommand command, CancellationToken cancellationToken)
    {
        var tenantId = command.ActorContext.TenantId
            ?? throw new InvalidOperationException("Authenticated tenant id is required.");
        var stakeholderId = command.ActorContext.StakeholderId
            ?? throw new InvalidOperationException("Authenticated stakeholder id is required.");
        const ReceiptSortField sortBy = ReceiptSortField.IssuedAt;
        const FinancialDocumentSortDirection direction = FinancialDocumentSortDirection.Descending;
        var page = await readModelRepository.ListReceiptsAsync(
            new ReceiptListRequest(
                FinancialDocumentAccessScope.ForCustomer(tenantId, stakeholderId, command.BillingAccountOwnerType),
                command.Limit,
                FinancialDocumentCursor.Decode(command.Cursor, sortBy, direction),
                sortBy,
                direction,
                Source: command.Source,
                IssuedFromUtc: command.IssuedFromUtc?.ToUniversalTime(),
                IssuedToUtc: command.IssuedToUtc?.ToUniversalTime()),
            cancellationToken);
        return new ListReceiptsResponse(
            page.Items.Select(ToResponse).ToArray(),
            page.Next is null ? null : FinancialDocumentCursor.Encode(sortBy, direction, page.Next));
    }

    internal static ReceiptSummaryResponse ToResponse(ReceiptListItemReadModel item) =>
        new(
            item.Id,
            item.Number,
            item.Description,
            item.Source.ToString(),
            item.BillingAccountOwnerType.ToString(),
            item.CurrencyCode,
            item.AmountReceived,
            item.IssuedAtUtc,
            item.VerifiedPaymentAtUtc,
            FinancialDocumentResponseMapper.CustomerPayment(item.Payment)!,
            FinancialDocumentResponseMapper.Reference(item.Invoice),
            FinancialDocumentResponseMapper.Subscription(item.Subscription),
            item.WalletTransactionId);
}
