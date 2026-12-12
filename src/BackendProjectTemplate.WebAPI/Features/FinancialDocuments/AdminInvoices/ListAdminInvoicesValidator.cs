using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.WebAPI.Features.Subscriptions;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminInvoices;

public sealed class ListAdminInvoicesValidator : AbstractValidator<ListAdminInvoicesRequest>
{
    public ListAdminInvoicesValidator()
    {
        FinancialDocumentRequestRules.Paging(
            this,
            request => request.Limit,
            request => request.Cursor,
            (request, cursor) => FinancialDocumentCursor.TryDecode(
                cursor,
                StrictEnumParser.ParseOptional<InvoiceSortField>(request.SortBy) ?? InvoiceSortField.IssuedAt,
                StrictEnumParser.ParseOptional<FinancialDocumentSortDirection>(request.SortDirection)
                    ?? FinancialDocumentSortDirection.Descending,
                out _));
        RuleFor(request => request.Status)
            .Must(StrictEnumParser.IsValidOrEmpty<InvoiceDisplayStatus>)
            .WithMessage("Status must be Draft, Issued, Overdue, Paid or Void.");
        RuleFor(request => request.SourceType)
            .Must(value => string.IsNullOrWhiteSpace(value) ||
                (StrictEnumParser.TryParse<FinancialDocumentSourceType>(value, out var source) &&
                    source != FinancialDocumentSourceType.PaymentTransaction))
            .WithMessage("SourceType must be SubscriptionPurchase, SubscriptionRenewal or ExternalBusinessOperation.");
        FinancialDocumentRequestRules.Search(this, request => request.Number, request => request.Customer);
        FinancialDocumentRequestRules.Currency(this, request => request.CurrencyCode);
        FinancialDocumentRequestRules.Sort<ListAdminInvoicesRequest, InvoiceSortField>(
            this,
            request => request.SortBy,
            request => request.SortDirection,
            "IssuedAt, DueAt, PaidAt, Total or Number");
        FinancialDocumentRequestRules.DateRange(this, request => request.IssuedFromUtc, request => request.IssuedToUtc, "IssuedToUtc", "IssuedFromUtc");
        FinancialDocumentRequestRules.DateRange(this, request => request.DueFromUtc, request => request.DueToUtc, "DueToUtc", "DueFromUtc");
        FinancialDocumentRequestRules.DateRange(this, request => request.PaidFromUtc, request => request.PaidToUtc, "PaidToUtc", "PaidFromUtc");
    }
}
