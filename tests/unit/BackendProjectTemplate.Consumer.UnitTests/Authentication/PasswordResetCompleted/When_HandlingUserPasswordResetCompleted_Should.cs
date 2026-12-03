using BackendProjectTemplate.Consumer.Authentication;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Authentication.Services;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;

namespace BackendProjectTemplate.Consumer.UnitTests.Authentication.PasswordResetCompleted;

public sealed class When_HandlingUserPasswordResetCompleted_Should
{
    [Fact]
    public async Task SendPasswordChangedNoticeWithDeviceButNoRawRequestData()
    {
        var stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
        var userAgentParser = Substitute.For<IUserAgentParserService>();
        var commandSender = Substitute.For<ICommandSender>();
        var messageContext = Substitute.For<IMessageContext>();
        messageContext.CorrelationId.Returns(Guid.CreateVersion7().ToString("N"));
        var stakeholder = new StakeholderReadModel(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            ConsumerTestData.Email(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            ConsumerTestData.FirstName(),
            ConsumerTestData.LastName(),
            null,
            true);
        stakeholderRepository.GetByStakeholderIdAsync(stakeholder.StakeholderId, Arg.Any<CancellationToken>())
            .Returns(stakeholder);
        var ipAddress = ConsumerTestData.IpAddress();
        var userAgent = ConsumerTestData.UserAgent();
        userAgentParser.Parse(userAgent).Returns(new UserAgentInfo("Desktop", "macOS", "Chrome"));
        var message = new UserPasswordResetCompleted(ipAddress, userAgent)
        {
            StakeholderId = stakeholder.StakeholderId,
            TenantId = stakeholder.TenantId,
            OccuredAt = new DateTimeOffset(2026, 11, 25, 11, 24, 0, TimeSpan.Zero)
        };

        await new UserPasswordResetCompletedHandler(
            Substitute.For<ICustomTelemetryContext>(),
            Substitute.For<ICurrentActorAccessor>(),
            messageContext,
            stakeholderRepository,
            userAgentParser,
            commandSender,
            Substitute.For<IUnitOfWork>(),
            TimeProvider.System,
            Substitute.For<ILogger<UserPasswordResetCompletedHandler>>(),
            Substitute.For<IRepository<MessageInbox>>()).HandleAsync(message, CancellationToken.None);

        await commandSender.Received(1).SendAsync(
            Arg.Is<SendNotificationCommand>(command =>
                command.NotificationType == NotificationType.PasswordResetSuccessful &&
                command.StakeholderId == stakeholder.StakeholderId &&
                command.MessageId == NotificationMessageId.Derive(message.MessageId, NotificationType.PasswordResetSuccessful, null) &&
                ((EmailNotificationContent)command.NotificationContent).Content["DeviceDescription"] == "Chrome on macOS" &&
                !((EmailNotificationContent)command.NotificationContent).Content.Values.Contains(ipAddress) &&
                !((EmailNotificationContent)command.NotificationContent).Content.Values.Contains(userAgent)),
            Arg.Any<CancellationToken>());
    }
}
