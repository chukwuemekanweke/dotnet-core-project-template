using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Localization;

namespace BackendProjectTemplate.Domain.Exports;

public static class ExportDefinitions
{
    private static readonly ExportDefinition AdministrativeAudit = new(
        ExportType.AdministrativeAudit,
        ApplicationPermissions.Audit.Export,
        "administrative-audit",
        "administrative-audit",
        "CSV",
        "Administrative Audit Logs",
        "Journaux d’audit administratif");

    public static bool TryGet(ExportType exportType, out ExportDefinition definition)
    {
        definition = exportType switch
        {
            ExportType.AdministrativeAudit => AdministrativeAudit,
            _ => null!
        };
        return definition is not null;
    }

    public static string GetLocalizedLabel(ExportDefinition definition, string language) =>
        SupportedLanguages.Normalize(language) == SupportedLanguages.French
            ? definition.FrenchLabel
            : definition.EnglishLabel;
}
