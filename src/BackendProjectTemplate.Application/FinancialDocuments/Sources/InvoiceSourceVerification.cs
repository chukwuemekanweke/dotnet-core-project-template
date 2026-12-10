using BackendProjectTemplate.Domain.FinancialDocuments;

namespace BackendProjectTemplate.Application.FinancialDocuments.Sources;

public sealed class InvoiceSourceVerification
{
    private InvoiceSourceVerification(
        InvoiceSourceAttribution? attribution,
        FinancialDocumentCurrency? currency,
        InvoiceSourceVerificationFailure? failure,
        string? failureDetail)
    {
        Attribution = attribution;
        Currency = currency;
        Failure = failure;
        FailureDetail = failureDetail;
    }

    public InvoiceSourceAttribution? Attribution { get; }
    public FinancialDocumentCurrency? Currency { get; }
    public InvoiceSourceVerificationFailure? Failure { get; }
    public string? FailureDetail { get; }
    public bool Succeeded => Attribution is not null && Currency is not null;

    public static InvoiceSourceVerification Success(InvoiceSourceAttribution attribution, FinancialDocumentCurrency currency) =>
        new(attribution, currency, null, null);

    public static InvoiceSourceVerification Rejected(InvoiceSourceVerificationFailure failure, string? detail = null) =>
        new(null, null, failure, detail);
}
