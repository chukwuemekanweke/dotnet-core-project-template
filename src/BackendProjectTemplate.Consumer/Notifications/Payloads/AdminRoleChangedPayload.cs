using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Localization;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal sealed record AdminRoleChangedPayload(
    string? FirstName,
    string RoleName,
    string ChangeKind,
    string? ChangedByName) : IEmailNotificationPayload
{
    public static bool IsSupported(string roleName, string changeKind) =>
        RoleDisplayName(roleName, SupportedLanguages.English) is not null &&
        changeKind is AdminRoleChangeKinds.Assigned or AdminRoleChangeKinds.Removed;

    public Dictionary<string, string> ToDictionary(string language)
    {
        var french = language.Trim().StartsWith(SupportedLanguages.French, StringComparison.OrdinalIgnoreCase);
        var role = RoleDisplayName(RoleName, language)
            ?? throw new InvalidOperationException($"Role '{RoleName}' has no display name.");
        var actor = string.IsNullOrWhiteSpace(ChangedByName)
            ? french ? "Un administrateur" : "An administrator"
            : ChangedByName.Trim();
        var assigned = ChangeKind == AdminRoleChangeKinds.Assigned;

        var (heading, summary) = (assigned, french) switch
        {
            (true, false) => ($"You’ve been given the {role} role", $"{actor} gave you the {role} role."),
            (false, false) => ($"Your {role} role was removed", $"{actor} removed your {role} role."),
            (true, true) => ($"Le rôle {role} vous a été attribué", $"{actor} vous a attribué le rôle {role}."),
            (false, true) => ($"Votre rôle {role} a été retiré", $"{actor} vous a retiré le rôle {role}.")
        };

        return new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["Heading"] = heading,
            ["ChangeSummary"] = summary
        };
    }

    private static string? RoleDisplayName(string roleName, string language)
    {
        var french = language.Trim().StartsWith(SupportedLanguages.French, StringComparison.OrdinalIgnoreCase);
        return roleName switch
        {
            ApplicationRoles.Administrator => french ? "Administrateur" : "Administrator",
            ApplicationRoles.ComplianceOfficer => french ? "Responsable de la conformité" : "Compliance officer",
            ApplicationRoles.FinanceOfficer => french ? "Responsable financier" : "Finance officer",
            ApplicationRoles.SupportAgent => french ? "Agent d’assistance" : "Support agent",
            _ => null
        };
    }
}
