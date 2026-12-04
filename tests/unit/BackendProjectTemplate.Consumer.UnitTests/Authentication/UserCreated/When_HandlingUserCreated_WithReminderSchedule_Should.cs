using BackendProjectTemplate.Consumer.Authentication;
using BackendProjectTemplate.Contracts.Commands.Authentication;
using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Microsoft.Extensions.Options;
using UserCreatedEvent = BackendProjectTemplate.Contracts.Events.UserCreated;

namespace BackendProjectTemplate.Consumer.UnitTests.Authentication.UserCreated;

public sealed class When_HandlingUserCreated_WithReminderSchedule_Should
{
    [Fact]
    public async Task ScheduleOneReminderPerConfiguredOffset()
    {
        var identityService = Substitute.For<IAuthenticationIdentityService>();
        var twoFactorOtpService = Substitute.For<ITwoFactorOtpService>();
        var stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
        var commandSender = Substitute.For<ICommandSender>();
        var messageContext = Substitute.For<IMessageContext>();
        messageContext.CorrelationId.Returns(Guid.CreateVersion7().ToString("N"));
        var user = AppUser.Create(ConsumerTestData.Email());
        var stakeholder = new StakeholderReadModel(
            Guid.CreateVersion7(),
            user.Id,
            user.Email!,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            ConsumerTestData.FirstName(),
            ConsumerTestData.LastName(),
            null,
            false);
        identityService.FindByIdAsync(user.Id).Returns(user);
        stakeholderRepository.GetByStakeholderIdAsync(stakeholder.StakeholderId, Arg.Any<CancellationToken>())
            .Returns(stakeholder);
        twoFactorOtpService.OtpExistsAsync(user.Id, OtpIntent.EmailConfirmation, Arg.Any<CancellationToken>())
            .Returns(true);
        var clock = TimeProvider.System;
        var signedUpAtUtc = clock.GetUtcNow();
        var schedule = new[] { TimeSpan.FromHours(24), TimeSpan.FromHours(72) };

        await new UserCreatedHandler(
            Substitute.For<ICustomTelemetryContext>(),
            Substitute.For<ICurrentActorAccessor>(),
            messageContext,
            identityService,
            stakeholderRepository,
            new EmailConfirmationOtpSender(twoFactorOtpService, commandSender, clock),
            commandSender,
            Options.Create(new EmailConfirmationReminderOptions { Schedule = schedule }),
            Substitute.For<IUnitOfWork>(),
            clock,
            Substitute.For<ILogger<UserCreatedHandler>>(),
            Substitute.For<IRepository<MessageInbox>>()).HandleAsync(
            new UserCreatedEvent
            {
                StakeholderId = stakeholder.StakeholderId,
                TenantId = stakeholder.TenantId,
                RequestedAtUtc = signedUpAtUtc,
                ExpiresAtUtc = signedUpAtUtc.Add(AuthenticationOtpDefaults.EmailConfirmationLifetime)
            },
            CancellationToken.None);

        await commandSender.Received(1).ScheduleSendAsync(
            Arg.Is<SendEmailConfirmationReminderCommand>(command =>
                command.ReminderSequence == 1 &&
                command.StakeholderId == stakeholder.StakeholderId &&
                command.TenantId == stakeholder.TenantId),
            signedUpAtUtc + schedule[0],
            Arg.Any<CancellationToken>());
        await commandSender.Received(1).ScheduleSendAsync(
            Arg.Is<SendEmailConfirmationReminderCommand>(command => command.ReminderSequence == 2),
            signedUpAtUtc + schedule[1],
            Arg.Any<CancellationToken>());
    }
}
