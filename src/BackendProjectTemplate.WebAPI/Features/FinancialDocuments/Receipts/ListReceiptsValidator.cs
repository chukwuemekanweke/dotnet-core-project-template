using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Receipts;

public sealed class ListReceiptsValidator : AbstractValidator<ListReceiptsRequest>
{
    public ListReceiptsValidator()
    {
        FinancialDocumentRequestRules.Paging(this, request => request.Page, request => request.PageSize);
        FinancialDocumentRequestRules.OwnerType(this, request => request.BillingAccountOwnerType);
        FinancialDocumentRequestRules.ReceiptSourceRule(this, request => request.Source);
        FinancialDocumentRequestRules.DateRange(this, request => request.IssuedFromUtc, request => request.IssuedToUtc, "IssuedToUtc", "IssuedFromUtc");
    }
}
