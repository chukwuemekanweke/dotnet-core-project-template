using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Localization;

namespace BackendProjectTemplate.Domain.Exports;

public static class ExportDefinitions
{
    private static readonly ExportDefinition AdministrativeAudit = new(
        ExportType.AdministrativeAudit,
        ExportAuthorizationStrategy.AdministrativePermission,
        ApplicationPermissions.Audit.Export,
        "administrative-audit",
        "administrative-audit",
        "CSV",
        "Administrative Audit Logs",
        "Journaux d’audit administratif");

    private static readonly ExportDefinition InvoicePdf = new(
        ExportType.InvoicePdf,
        ExportAuthorizationStrategy.FinancialDocument,
        ApplicationPermissions.FinancialDocuments.Read,
        "invoice-pdf",
        "invoice",
        "PDF",
        "Invoice",
        "Facture");

    private static readonly ExportDefinition ReceiptPdf = new(
        ExportType.ReceiptPdf,
        ExportAuthorizationStrategy.FinancialDocument,
        ApplicationPermissions.FinancialDocuments.Read,
        "receipt-pdf",
        "receipt",
        "PDF",
        "Receipt",
        "Reçu");

    public static bool TryGet(ExportType exportType, out ExportDefinition definition)
    {
        definition = exportType switch
        {
            ExportType.AdministrativeAudit => AdministrativeAudit,
            ExportType.InvoicePdf => InvoicePdf,
            ExportType.ReceiptPdf => ReceiptPdf,
            _ => null!
        };
        return definition is not null;
    }

    public static string GetLocalizedLabel(ExportDefinition definition, string language) =>
        SupportedLanguages.Normalize(language) == SupportedLanguages.French
            ? definition.FrenchLabel
            : definition.EnglishLabel;
}
