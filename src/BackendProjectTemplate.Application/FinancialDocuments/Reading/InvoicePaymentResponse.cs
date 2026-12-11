namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>
/// Payment eligibility decided by the server. <see cref="IsPayable"/> is the only flag a client may use to offer a pay
/// action; <see cref="Availability"/> explains it. Display status and payment eligibility are independent.
/// </summary>
public sealed record InvoicePaymentResponse(
    bool IsPayable,
    string Availability,
    InvoiceAutomaticCollectionResponse? AutomaticCollection);
