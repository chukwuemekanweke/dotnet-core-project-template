using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using Microsoft.Extensions.Logging;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetInvoice;

/// <summary>Returns <see langword="null"/> both for a missing invoice and for one the customer may not read.</summary>
public sealed class GetInvoiceHandler(
    IFinancialDocumentReadModelRepository readModelRepository,
    TimeProvider timeProvider,
    ILogger<GetInvoiceHandler> logger)
{
    public async Task<InvoiceDetailResponse?> HandleAsync(GetInvoiceCommand command, CancellationToken cancellationToken)
    {
        var tenantId = command.ActorContext.TenantId
            ?? throw new InvalidOperationException("Authenticated tenant id is required.");
        var stakeholderId = command.ActorContext.StakeholderId
            ?? throw new InvalidOperationException("Authenticated stakeholder id is required.");
        var detail = await readModelRepository.GetInvoiceAsync(
            FinancialDocumentAccessScope.ForCustomer(tenantId, stakeholderId),
            command.InvoiceId,
            cancellationToken);
        if (detail is null)
        {
            logger.LogInformation(
                "Invoice {InvoiceId} was not found within the billing accounts accessible to stakeholder {StakeholderId}.",
                command.InvoiceId,
                stakeholderId);
            return null;
        }

        var item = detail.Summary;
        var displayStatus = FinancialDocumentResponseMapper.DisplayStatus(item, timeProvider.GetUtcNow());
        return new InvoiceDetailResponse(
            item.Id,
            item.Number ?? string.Empty,
            item.Description,
            item.Status.ToString(),
            displayStatus.ToString(),
            displayStatus == InvoiceDisplayStatus.Overdue,
            item.SourceType.ToString(),
            item.BillingAccountOwnerType.ToString(),
            item.CurrencyCode,
            item.CurrencyMinorUnitExponent,
            FinancialDocumentPaging.AmountUnit,
            item.Subtotal,
            item.TotalDiscount,
            item.TaxAmount,
            item.GrandTotal,
            FinancialDocumentResponseMapper.AmountPaid(item),
            FinancialDocumentResponseMapper.AmountDue(item),
            item.IssuedAtUtc,
            item.DueAtUtc,
            item.PaidAtUtc,
            item.VoidedAtUtc,
            FinancialDocumentResponseMapper.Party(detail.Issuer),
            FinancialDocumentResponseMapper.Party(detail.Recipient),
            FinancialDocumentResponseMapper.Lines(detail.Lines),
            FinancialDocumentResponseMapper.TaxBreakdown(detail.Lines),
            FinancialDocumentResponseMapper.Payment(item),
            FinancialDocumentResponseMapper.CustomerPayment(detail.Settlement),
            FinancialDocumentResponseMapper.Reference(item.Receipt),
            FinancialDocumentResponseMapper.Subscription(item.Subscription));
    }
}
