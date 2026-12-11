namespace BackendProjectTemplate.Application.FinancialDocuments;

/// <summary>
/// Either a complete issuance context, or one of the documented business exclusions. Configuration or data that makes
/// an eligible operation impossible to document is never a resolution: it raises
/// <see cref="FinancialDocumentIssuanceException"/>.
/// </summary>
public sealed record FinancialDocumentIssuanceResolution(
    FinancialDocumentIssuanceStatus Status,
    FinancialDocumentIssuanceContextResolver.ResolvedContext? Context)
{
    public static FinancialDocumentIssuanceResolution Disabled { get; } = new(FinancialDocumentIssuanceStatus.Disabled, null);

    public static FinancialDocumentIssuanceResolution BeforeActivationBoundary { get; } =
        new(FinancialDocumentIssuanceStatus.BeforeActivationBoundary, null);

    public static FinancialDocumentIssuanceResolution Resolved(FinancialDocumentIssuanceContextResolver.ResolvedContext context) =>
        new(FinancialDocumentIssuanceStatus.Resolved, context);
}
