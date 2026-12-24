using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminInvoices;

public sealed class GetAdminInvoiceStatisticsValidator : AbstractValidator<GetAdminInvoiceStatisticsRequest>
{
    public GetAdminInvoiceStatisticsValidator()
    {
        FinancialDocumentRequestRules.Currency(this, request => request.CurrencyCode);
        FinancialDocumentRequestRules.DateRange(
            this,
            request => request.IssuedFromUtc,
            request => request.IssuedToUtc,
            "IssuedToUtc",
            "IssuedFromUtc");
    }
}
