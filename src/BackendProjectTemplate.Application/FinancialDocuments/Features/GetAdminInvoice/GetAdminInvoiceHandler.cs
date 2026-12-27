using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoice;

public sealed class GetAdminInvoiceHandler(
    IFinancialDocumentReadModelRepository readModelRepository,
    TimeProvider timeProvider)
{
    public async Task<AdminInvoiceDetailResponse?> HandleAsync(
        GetAdminInvoiceCommand command,
        CancellationToken cancellationToken)
    {
        var detail = await readModelRepository.GetInvoiceAsync(
            FinancialDocumentAccessScope.Administrative,
            command.InvoiceId,
            cancellationToken);
        if (detail is null)
        {
            return null;
        }

        var item = detail.Summary;
        var now = timeProvider.GetUtcNow();
        var displayStatus = FinancialDocumentResponseMapper.DisplayStatus(item, now);
        return new AdminInvoiceDetailResponse(
            item.Id,
            item.Number,
            item.Description,
            item.Status.ToString(),
            displayStatus.ToString(),
            displayStatus == InvoiceDisplayStatus.Overdue,
            item.SourceType.ToString(),
            item.TenantId,
            item.BillingAccountId,
            item.BillingAccountOwnerType.ToString(),
            detail.BillingAccountDisplayName,
            item.CurrencyCode,
            item.Subtotal,
            item.TotalDiscount,
            item.TaxAmount,
            item.GrandTotal,
            FinancialDocumentResponseMapper.AmountPaid(item),
            FinancialDocumentResponseMapper.AmountDue(item),
            detail.CreatedAtUtc,
            item.IssuedAtUtc,
            item.DueAtUtc,
            item.PaidAtUtc,
            item.VoidedAtUtc,
            detail.LastStatusTransitionAtUtc,
            detail.VoidReason,
            detail.VoidedBy,
            detail.DocumentVersion,
            FinancialDocumentResponseMapper.Party(detail.Issuer),
            FinancialDocumentResponseMapper.Party(detail.Recipient),
            FinancialDocumentResponseMapper.Lines(detail.Lines),
            FinancialDocumentResponseMapper.TaxBreakdown(detail.Lines),
            FinancialDocumentResponseMapper.Payment(item, now),
            detail.SourcePaymentTransactionId,
            FinancialDocumentResponseMapper.AdminPayment(detail.Settlement),
            FinancialDocumentResponseMapper.Reference(item.Receipt),
            FinancialDocumentResponseMapper.Subscription(item.Subscription));
    }
}
