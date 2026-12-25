using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminInvoices;

/// <summary>
/// Cross-tenant invoice search for administrators holding <c>financial-documents.read</c>; a tenant filter narrows the
/// result but never grants access. Filtering, ordering and counting run in the database.
/// </summary>
public sealed class ListAdminInvoicesHandler(
    IFinancialDocumentReadModelRepository readModelRepository,
    TimeProvider timeProvider)
{
    public async Task<ListAdminInvoicesResponse> HandleAsync(
        ListAdminInvoicesCommand command,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var page = await readModelRepository.ListInvoicesAsync(
            new InvoiceListRequest(
                FinancialDocumentAccessScope.Administrative,
                now,
                command.Limit,
                FinancialDocumentCursor.Decode(command.Cursor, command.SortBy, command.SortDirection),
                command.SortBy,
                command.SortDirection,
                command.Status,
                command.Overdue,
                command.Number,
                command.TenantId,
                command.BillingAccountId,
                command.StakeholderId,
                command.Customer,
                command.SourceType,
                command.CurrencyCode?.Trim().ToUpperInvariant(),
                command.IssuedFromUtc?.ToUniversalTime(),
                command.IssuedToUtc?.ToUniversalTime(),
                command.DueFromUtc?.ToUniversalTime(),
                command.DueToUtc?.ToUniversalTime(),
                command.PaidFromUtc?.ToUniversalTime(),
                command.PaidToUtc?.ToUniversalTime()),
            cancellationToken);
        return new ListAdminInvoicesResponse(
            page.Items.Select(item => ToResponse(item, now)).ToArray(),
            page.Next is null ? null : FinancialDocumentCursor.Encode(command.SortBy, command.SortDirection, page.Next));
    }

    internal static AdminInvoiceSummaryResponse ToResponse(InvoiceListItemReadModel item, DateTimeOffset now)
    {
        var displayStatus = FinancialDocumentResponseMapper.DisplayStatus(item, now);
        return new AdminInvoiceSummaryResponse(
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
            item.RecipientName,
            item.RecipientEmail,
            item.CurrencyCode,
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
            FinancialDocumentResponseMapper.Payment(item, now),
            FinancialDocumentResponseMapper.Reference(item.Receipt),
            FinancialDocumentResponseMapper.Subscription(item.Subscription));
    }
}
