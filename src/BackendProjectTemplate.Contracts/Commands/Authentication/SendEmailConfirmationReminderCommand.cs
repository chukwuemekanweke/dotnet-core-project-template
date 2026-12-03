namespace BackendProjectTemplate.Contracts.Commands.Authentication;

/// <summary>Scheduled at sign-up; re-validates that the email is still unconfirmed before sending.</summary>
public sealed record SendEmailConfirmationReminderCommand(int ReminderSequence) : BaseCommand;
