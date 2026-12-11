using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminReceipt;

public sealed class GetAdminReceiptHandler(IFinancialDocumentReadModelRepository readModelRepository)
{
    public async Task<AdminReceiptDetailResponse?> HandleAsync(
        GetAdminReceiptCommand command,
        CancellationToken cancellationToken)
    {
        var detail = await readModelRepository.GetReceiptAsync(
            FinancialDocumentAccessScope.Administrative,
            command.ReceiptId,
            cancellationToken);
        if (detail is null)
        {
            return null;
        }

        var item = detail.Summary;
        return new AdminReceiptDetailResponse(
            item.Id,
            item.Number,
            item.Description,
            item.Source.ToString(),
            item.TenantId,
            item.BillingAccountId,
            item.BillingAccountOwnerType.ToString(),
            detail.BillingAccountDisplayName,
            item.CurrencyCode,
            item.CurrencyMinorUnitExponent,
            FinancialDocumentPaging.AmountUnit,
            item.AmountReceived,
            item.IssuedAtUtc,
            item.VerifiedPaymentAtUtc,
            detail.DocumentVersion,
            FinancialDocumentResponseMapper.Party(detail.Issuer)!,
            FinancialDocumentResponseMapper.Party(detail.Recipient)!,
            FinancialDocumentResponseMapper.AdminPayment(item.Payment)!,
            FinancialDocumentResponseMapper.Reference(item.Invoice),
            FinancialDocumentResponseMapper.Breakdown(detail.InvoiceBreakdown),
            FinancialDocumentResponseMapper.Subscription(item.Subscription),
            item.WalletTransactionId);
    }
}
