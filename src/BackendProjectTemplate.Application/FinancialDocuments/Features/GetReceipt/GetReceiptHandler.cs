using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using Microsoft.Extensions.Logging;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetReceipt;

/// <summary>Returns <see langword="null"/> both for a missing receipt and for one the customer may not read.</summary>
public sealed class GetReceiptHandler(
    IFinancialDocumentReadModelRepository readModelRepository,
    ILogger<GetReceiptHandler> logger)
{
    public async Task<ReceiptDetailResponse?> HandleAsync(GetReceiptCommand command, CancellationToken cancellationToken)
    {
        var tenantId = command.ActorContext.TenantId
            ?? throw new InvalidOperationException("Authenticated tenant id is required.");
        var stakeholderId = command.ActorContext.StakeholderId
            ?? throw new InvalidOperationException("Authenticated stakeholder id is required.");
        var detail = await readModelRepository.GetReceiptAsync(
            FinancialDocumentAccessScope.ForCustomer(tenantId, stakeholderId),
            command.ReceiptId,
            cancellationToken);
        if (detail is null)
        {
            logger.LogInformation(
                "Receipt {ReceiptId} was not found within the billing accounts accessible to stakeholder {StakeholderId}.",
                command.ReceiptId,
                stakeholderId);
            return null;
        }

        var item = detail.Summary;
        return new ReceiptDetailResponse(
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
            FinancialDocumentResponseMapper.Party(detail.Issuer)!,
            FinancialDocumentResponseMapper.Party(detail.Recipient)!,
            FinancialDocumentResponseMapper.CustomerPayment(item.Payment)!,
            FinancialDocumentResponseMapper.Reference(item.Invoice),
            FinancialDocumentResponseMapper.Breakdown(detail.InvoiceBreakdown),
            FinancialDocumentResponseMapper.Subscription(item.Subscription),
            item.WalletTransactionId);
    }
}
