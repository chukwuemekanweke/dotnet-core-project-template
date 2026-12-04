using BackendProjectTemplate.Application.Stakeholders.Features.UpdatePreferences;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Localization;
using BackendProjectTemplate.Domain.Stakeholders;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.Stakeholders.UpdatePreferences;

public sealed class When_UpdatingBillingReminderPreference_Should
{
    private readonly IRepository<Stakeholder> _repository = Substitute.For<IRepository<Stakeholder>>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly Stakeholder _stakeholder = Stakeholder.Create(
        Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "Ada", "Lovelace");

    public When_UpdatingBillingReminderPreference_Should()
    {
        _repository.GetByIdAsync(_stakeholder.Id, Arg.Any<CancellationToken>()).Returns(_stakeholder);
    }

    [Fact]
    public async Task OptOutWhenRequested()
    {
        var result = await HandleAsync(_stakeholder.TenantId, billingReminderEmails: false);

        result.Status.ShouldBe(UpdatePreferencesStatus.Success);
        _stakeholder.BillingReminderEmailsEnabled.ShouldBeFalse();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LeaveTheSettingUnchangedWhenOmitted()
    {
        _stakeholder.SetBillingReminderEmails(false);

        await HandleAsync(_stakeholder.TenantId, billingReminderEmails: null);

        _stakeholder.BillingReminderEmailsEnabled.ShouldBeFalse();
    }

    [Fact]
    public async Task RejectAnotherTenantsStakeholder()
    {
        var result = await HandleAsync(Guid.CreateVersion7(), billingReminderEmails: false);

        result.Status.ShouldBe(UpdatePreferencesStatus.StakeholderNotFound);
        _stakeholder.BillingReminderEmailsEnabled.ShouldBeTrue();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private Task<UpdatePreferencesResult> HandleAsync(Guid tenantId, bool? billingReminderEmails) =>
        new UpdatePreferencesHandler(_repository, _unitOfWork, Substitute.For<ILogger<UpdatePreferencesHandler>>())
            .HandleAsync(
                new UpdatePreferencesCommand(
                    StakeholderThemes.Default,
                    SupportedLanguages.Default,
                    new ActorContext(_stakeholder.Id, tenantId, "correlation", "flow"),
                    billingReminderEmails),
                CancellationToken.None);
}
