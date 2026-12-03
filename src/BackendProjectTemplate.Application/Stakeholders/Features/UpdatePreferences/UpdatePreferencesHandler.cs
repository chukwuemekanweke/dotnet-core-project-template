using BackendProjectTemplate.Domain.Common.Localization;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Stakeholders;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Microsoft.Extensions.Logging;

namespace BackendProjectTemplate.Application.Stakeholders.Features.UpdatePreferences;

public sealed class UpdatePreferencesHandler(
    IRepository<Stakeholder> stakeholderRepository,
    IUnitOfWork unitOfWork,
    ILogger<UpdatePreferencesHandler> logger)
{
    public async Task<UpdatePreferencesResult> HandleAsync(
        UpdatePreferencesCommand command,
        CancellationToken cancellationToken)
    {
        var stakeholderId = command.ActorContext.StakeholderId;
        var tenantId = command.ActorContext.TenantId;
        if (!stakeholderId.HasValue || !tenantId.HasValue)
        {
            return new UpdatePreferencesResult(UpdatePreferencesStatus.NotAuthenticated);
        }

        if (!StakeholderThemes.All.Contains(command.Theme, StringComparer.OrdinalIgnoreCase) ||
            !SupportedLanguages.IsSupported(command.Language))
        {
            return new UpdatePreferencesResult(UpdatePreferencesStatus.ValidationFailed);
        }

        var stakeholder = await stakeholderRepository.GetByIdAsync(stakeholderId.Value, cancellationToken);
        if (stakeholder is null || stakeholder.TenantId != tenantId.Value)
        {
            return new UpdatePreferencesResult(UpdatePreferencesStatus.StakeholderNotFound);
        }

        stakeholder.UpdatePreferences(command.Theme, command.Language);
        // Omitted means unchanged, so a client that only knows theme/language cannot reset the email setting.
        if (command.BillingReminderEmails is { } billingReminderEmails &&
            stakeholder.SetBillingReminderEmails(billingReminderEmails))
        {
            logger.LogInformation(
                "Stakeholder {StakeholderId} set billing reminder emails to {Enabled}.",
                stakeholder.Id,
                billingReminderEmails);
        }

        stakeholderRepository.Update(stakeholder);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new UpdatePreferencesResult(UpdatePreferencesStatus.Success);
    }
}
