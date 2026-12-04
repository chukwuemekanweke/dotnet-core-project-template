namespace BackendProjectTemplate.WebAPI.Features.Stakeholders.Preferences;

/// <param name="BillingReminderEmails">Optional. Omit to leave the setting unchanged.</param>
public sealed record UpdatePreferencesRequest(string Theme, string Language, bool? BillingReminderEmails = null);
