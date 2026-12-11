using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminReceipts;

public sealed class ListAdminReceiptsValidator : AbstractValidator<ListAdminReceiptsRequest>
{
    public ListAdminReceiptsValidator()
    {
        FinancialDocumentRequestRules.Paging(this, request => request.Page, request => request.PageSize);
        FinancialDocumentRequestRules.ReceiptSourceRule(this, request => request.Source);
        FinancialDocumentRequestRules.Search(this, request => request.Number, request => request.Customer);
        FinancialDocumentRequestRules.Currency(this, request => request.CurrencyCode);
        FinancialDocumentRequestRules.Sort<ListAdminReceiptsRequest, ReceiptSortField>(
            this,
            request => request.SortBy,
            request => request.SortDirection,
            "IssuedAt, PaidAt, Amount or Number");
        FinancialDocumentRequestRules.DateRange(this, request => request.IssuedFromUtc, request => request.IssuedToUtc, "IssuedToUtc", "IssuedFromUtc");
        FinancialDocumentRequestRules.DateRange(this, request => request.PaidFromUtc, request => request.PaidToUtc, "PaidToUtc", "PaidFromUtc");
    }
}
