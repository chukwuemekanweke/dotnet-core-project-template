namespace BackendProjectTemplate.Application.Stakeholders.Features.GetPreferences;

/// <param name="BillingReminderEmails">Optional renewal-reminder emails. Security, account, KYC and other
/// billing notices are mandatory and have no setting.</param>
public sealed record GetPreferencesResponse(string Theme, string Language, bool BillingReminderEmails);
