using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.WebAPI.Features.Subscriptions;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Invoices;

public sealed class ListInvoicesValidator : AbstractValidator<ListInvoicesRequest>
{
    public ListInvoicesValidator()
    {
        FinancialDocumentRequestRules.Paging(
            this,
            request => request.Limit,
            request => request.Cursor,
            (request, cursor) => FinancialDocumentCursor.TryDecode(
                cursor, InvoiceSortField.IssuedAt, FinancialDocumentSortDirection.Descending, out _));
        FinancialDocumentRequestRules.OwnerType(this, request => request.BillingAccountOwnerType);
        RuleFor(request => request.Status)
            .Must(value => string.IsNullOrWhiteSpace(value) ||
                (StrictEnumParser.TryParse<InvoiceDisplayStatus>(value, out var status) && status != InvoiceDisplayStatus.Draft))
            .WithMessage("Status must be Issued, Overdue, Paid or Void.");
        FinancialDocumentRequestRules.DateRange(this, request => request.IssuedFromUtc, request => request.IssuedToUtc, "IssuedToUtc", "IssuedFromUtc");
    }
}
