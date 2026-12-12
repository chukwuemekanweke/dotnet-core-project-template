using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminReceipts;

/// <summary>Cross-tenant receipt search for administrators holding <c>financial-documents.read</c>.</summary>
public sealed class ListAdminReceiptsHandler(IFinancialDocumentReadModelRepository readModelRepository)
{
    public async Task<ListAdminReceiptsResponse> HandleAsync(
        ListAdminReceiptsCommand command,
        CancellationToken cancellationToken)
    {
        var page = await readModelRepository.ListReceiptsAsync(
            new ReceiptListRequest(
                FinancialDocumentAccessScope.Administrative,
                command.Limit,
                FinancialDocumentCursor.Decode(command.Cursor, command.SortBy, command.SortDirection),
                command.SortBy,
                command.SortDirection,
                command.Number,
                command.TenantId,
                command.BillingAccountId,
                command.StakeholderId,
                command.Customer,
                command.Source,
                command.CurrencyCode?.Trim().ToUpperInvariant(),
                command.IssuedFromUtc?.ToUniversalTime(),
                command.IssuedToUtc?.ToUniversalTime(),
                command.PaidFromUtc?.ToUniversalTime(),
                command.PaidToUtc?.ToUniversalTime()),
            cancellationToken);
        return new ListAdminReceiptsResponse(
            page.Items.Select(ToResponse).ToArray(),
            page.Next is null ? null : FinancialDocumentCursor.Encode(command.SortBy, command.SortDirection, page.Next));
    }

    internal static AdminReceiptSummaryResponse ToResponse(ReceiptListItemReadModel item) =>
        new(
            item.Id,
            item.Number,
            item.Description,
            item.Source.ToString(),
            item.TenantId,
            item.BillingAccountId,
            item.BillingAccountOwnerType.ToString(),
            item.RecipientName,
            item.RecipientEmail,
            item.CurrencyCode,
            item.AmountReceived,
            item.IssuedAtUtc,
            item.VerifiedPaymentAtUtc,
            FinancialDocumentResponseMapper.AdminPayment(item.Payment)!,
            FinancialDocumentResponseMapper.Reference(item.Invoice),
            FinancialDocumentResponseMapper.Subscription(item.Subscription),
            item.WalletTransactionId);
}
