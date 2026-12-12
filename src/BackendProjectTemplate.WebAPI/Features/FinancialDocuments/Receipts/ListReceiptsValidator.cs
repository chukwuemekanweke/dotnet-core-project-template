using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Receipts;

public sealed class ListReceiptsValidator : AbstractValidator<ListReceiptsRequest>
{
    public ListReceiptsValidator()
    {
        FinancialDocumentRequestRules.Paging(
            this,
            request => request.Limit,
            request => request.Cursor,
            (request, cursor) => FinancialDocumentCursor.TryDecode(
                cursor, ReceiptSortField.IssuedAt, FinancialDocumentSortDirection.Descending, out _));
        FinancialDocumentRequestRules.OwnerType(this, request => request.BillingAccountOwnerType);
        FinancialDocumentRequestRules.ReceiptSourceRule(this, request => request.Source);
        FinancialDocumentRequestRules.DateRange(this, request => request.IssuedFromUtc, request => request.IssuedToUtc, "IssuedToUtc", "IssuedFromUtc");
    }
}
