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
        var page = await readModelRepository.ListReceiptsAsync(
            new ReceiptListRequest(
                FinancialDocumentAccessScope.ForCustomer(tenantId, stakeholderId, command.BillingAccountOwnerType),
                command.Page,
                command.PageSize,
                Source: command.Source,
                IssuedFromUtc: command.IssuedFromUtc?.ToUniversalTime(),
                IssuedToUtc: command.IssuedToUtc?.ToUniversalTime()),
            cancellationToken);
        return new ListReceiptsResponse(
            page.Items.Select(ToResponse).ToArray(),
            command.Page,
            command.PageSize,
            page.TotalCount);
    }

    internal static ReceiptSummaryResponse ToResponse(ReceiptListItemReadModel item) =>
        new(
            item.Id,
            item.Number,
            item.Description,
            item.Source.ToString(),
            item.BillingAccountOwnerType.ToString(),
            item.CurrencyCode,
            item.CurrencyMinorUnitExponent,
            FinancialDocumentPaging.AmountUnit,
            item.AmountReceived,
            item.IssuedAtUtc,
            item.VerifiedPaymentAtUtc,
            FinancialDocumentResponseMapper.CustomerPayment(item.Payment)!,
            FinancialDocumentResponseMapper.Reference(item.Invoice),
            FinancialDocumentResponseMapper.Subscription(item.Subscription),
            item.WalletTransactionId);
}
