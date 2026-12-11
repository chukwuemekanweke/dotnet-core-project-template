using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;

public sealed class ListInvoicesHandler(
    IFinancialDocumentReadModelRepository readModelRepository,
    TimeProvider timeProvider)
{
    public async Task<ListInvoicesResponse> HandleAsync(ListInvoicesCommand command, CancellationToken cancellationToken)
    {
        var tenantId = command.ActorContext.TenantId
            ?? throw new InvalidOperationException("Authenticated tenant id is required.");
        var stakeholderId = command.ActorContext.StakeholderId
            ?? throw new InvalidOperationException("Authenticated stakeholder id is required.");
        var now = timeProvider.GetUtcNow();
        var page = await readModelRepository.ListInvoicesAsync(
            new InvoiceListRequest(
                FinancialDocumentAccessScope.ForCustomer(tenantId, stakeholderId, command.BillingAccountOwnerType),
                now,
                command.Page,
                command.PageSize,
                Status: command.Status,
                IssuedFromUtc: command.IssuedFromUtc?.ToUniversalTime(),
                IssuedToUtc: command.IssuedToUtc?.ToUniversalTime()),
            cancellationToken);
        return new ListInvoicesResponse(
            page.Items.Select(item => ToResponse(item, now)).ToArray(),
            command.Page,
            command.PageSize,
            page.TotalCount);
    }

    internal static InvoiceSummaryResponse ToResponse(InvoiceListItemReadModel item, DateTimeOffset now)
    {
        var displayStatus = FinancialDocumentResponseMapper.DisplayStatus(item, now);
        return new InvoiceSummaryResponse(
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
            FinancialDocumentResponseMapper.Payment(item),
            FinancialDocumentResponseMapper.Reference(item.Receipt),
            FinancialDocumentResponseMapper.Subscription(item.Subscription));
    }
}
