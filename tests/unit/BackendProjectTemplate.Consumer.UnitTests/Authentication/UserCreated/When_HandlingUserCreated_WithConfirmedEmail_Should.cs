using BackendProjectTemplate.Consumer.Authentication;
using BackendProjectTemplate.Contracts.Commands.Authentication;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Microsoft.Extensions.Options;
using UserCreatedEvent = BackendProjectTemplate.Contracts.Events.UserCreated;

namespace BackendProjectTemplate.Consumer.UnitTests.Authentication.UserCreated;

public sealed class When_HandlingUserCreated_WithConfirmedEmail_Should
{
    [Fact]
    public async Task CaptureSkippedEventWithReason()
    {
        var identityService = Substitute.For<IAuthenticationIdentityService>();
        var twoFactorOtpService = Substitute.For<ITwoFactorOtpService>();
        var stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
        var customTelemetryContext = Substitute.For<ICustomTelemetryContext>();
        var messageContext = Substitute.For<IMessageContext>();
        var stakeholderId = Guid.CreateVersion7();
        var tenantId = Guid.CreateVersion7();
        var user = AppUser.Create(ConsumerTestData.Email());
        user.MarkEmailVerified();
        var stakeholder = new StakeholderReadModel(
            stakeholderId,
            user.Id,
            user.Email!,
            tenantId,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            ConsumerTestData.FirstName(),
            ConsumerTestData.LastName(),
            null,
            false);
        identityService.FindByIdAsync(user.Id).Returns(user);
        stakeholderRepository.GetByStakeholderIdAsync(stakeholderId, Arg.Any<CancellationToken>())
            .Returns(stakeholder);
        messageContext.CorrelationId.Returns(Guid.CreateVersion7().ToString("N"));
        var clock = TimeProvider.System;
        var commandSender = Substitute.For<ICommandSender>();
        var messageId = Guid.CreateVersion7();

        await new UserCreatedHandler(
            customTelemetryContext,
            Substitute.For<ICurrentActorAccessor>(),
            messageContext,
            identityService,
            stakeholderRepository,
            new EmailConfirmationOtpSender(twoFactorOtpService, Substitute.For<ICommandSender>(), clock),
            commandSender,
            Options.Create(new EmailConfirmationReminderOptions { Schedule = [TimeSpan.FromDays(1)] }),
            Substitute.For<IUnitOfWork>(),
            clock,
            Substitute.For<ILogger<UserCreatedHandler>>(),
            Substitute.For<IRepository<MessageInbox>>()).HandleAsync(
            new UserCreatedEvent
            {
                MessageId = messageId,
                StakeholderId = stakeholderId,
                TenantId = tenantId,
                RequestedAtUtc = clock.GetUtcNow(),
                ExpiresAtUtc = clock.GetUtcNow().Add(AuthenticationOtpDefaults.EmailConfirmationLifetime)
            },
            CancellationToken.None);

        await twoFactorOtpService.DidNotReceiveWithAnyArgs().OtpExistsAsync(default, default, default);
        await commandSender.Received(1).SendAsync(
            Arg.Is<SendNotificationCommand>(command =>
                command.NotificationType == NotificationType.AccountCreated &&
                command.StakeholderId == stakeholderId &&
                command.TenantId == tenantId &&
                command.MessageId == NotificationMessageId.Derive(messageId, NotificationType.AccountCreated, null)),
            Arg.Any<CancellationToken>());
        await commandSender.DidNotReceiveWithAnyArgs().ScheduleSendAsync<SendEmailConfirmationReminderCommand>(default!, default, default);
        customTelemetryContext.Received(1).AddCustomEvent(
            Observability.EventNames.Authentication.EmailConfirmationOtpSendSkipped,
            Arg.Is<Dictionary<string, string>>(properties =>
                properties[Observability.PropertyNames.Common.StakeholderId] == stakeholderId.ToString() &&
                properties[Observability.PropertyNames.Common.FailureReason] == ObservabilityFailureReasons.AlreadyConfirmed));
    }
}
