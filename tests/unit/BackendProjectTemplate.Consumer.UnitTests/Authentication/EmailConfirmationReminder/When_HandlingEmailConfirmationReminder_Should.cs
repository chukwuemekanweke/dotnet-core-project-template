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

namespace BackendProjectTemplate.Consumer.UnitTests.Authentication.EmailConfirmationReminder;

public sealed class When_HandlingEmailConfirmationReminder_Should
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly IAuthenticationIdentityService _identityService = Substitute.For<IAuthenticationIdentityService>();
    private readonly ITwoFactorOtpService _twoFactorOtpService = Substitute.For<ITwoFactorOtpService>();
    private readonly IStakeholderReadModelRepository _stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
    private readonly ICommandSender _commandSender = Substitute.For<ICommandSender>();
    private readonly IMessageContext _messageContext = Substitute.For<IMessageContext>();
    private readonly FixedTimeProvider _clock = new(Now);

    public When_HandlingEmailConfirmationReminder_Should()
    {
        _messageContext.CorrelationId.Returns(Guid.CreateVersion7().ToString("N"));
        _twoFactorOtpService.GenerateOtpAsync(
                Arg.Any<Guid>(),
                OtpIntent.EmailConfirmation,
                Arg.Any<CancellationToken>(),
                6,
                false,
                Arg.Any<DateTimeOffset?>())
            .Returns(new TwoFactorOtp("123456", Now + AuthenticationOtpDefaults.EmailConfirmationLifetime));
    }

    [Fact]
    public async Task SendFollowUpWithFreshCodeWhileEmailIsUnconfirmed()
    {
        var (user, stakeholder) = Arrange(emailConfirmed: false);
        var command = CreateCommand(stakeholder);

        await CreateHandler().HandleAsync(command, CancellationToken.None);

        await _twoFactorOtpService.Received(1).GenerateOtpAsync(
            user.Id,
            OtpIntent.EmailConfirmation,
            Arg.Any<CancellationToken>(),
            6,
            false,
            Now + AuthenticationOtpDefaults.EmailConfirmationLifetime);
        await _commandSender.Received(1).SendAsync(
            Arg.Is<SendNotificationCommand>(sent =>
                sent.NotificationType == NotificationType.EmailConfirmationFollowUp &&
                sent.StakeholderId == stakeholder.StakeholderId &&
                sent.DeliverBeforeUtc == Now + AuthenticationOtpDefaults.EmailConfirmationLifetime &&
                sent.MessageId == NotificationMessageId.Derive(command.MessageId, NotificationType.EmailConfirmationFollowUp, null)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendNothingOnceTheEmailIsConfirmed()
    {
        var (_, stakeholder) = Arrange(emailConfirmed: true);

        await CreateHandler().HandleAsync(CreateCommand(stakeholder), CancellationToken.None);

        await _twoFactorOtpService.DidNotReceiveWithAnyArgs().GenerateOtpAsync(default, default, default, default, default, default);
        await _commandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task SendNothingWhenTheTenantDoesNotMatch()
    {
        var (_, stakeholder) = Arrange(emailConfirmed: false);
        var command = CreateCommand(stakeholder) with { TenantId = Guid.CreateVersion7() };

        await CreateHandler().HandleAsync(command, CancellationToken.None);

        await _commandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    private (AppUser User, StakeholderReadModel Stakeholder) Arrange(bool emailConfirmed)
    {
        var user = AppUser.Create(ConsumerTestData.Email());
        if (emailConfirmed)
        {
            user.MarkEmailVerified();
        }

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
            emailConfirmed);
        _identityService.FindByIdAsync(user.Id).Returns(user);
        _stakeholderRepository.GetByStakeholderIdAsync(stakeholder.StakeholderId, Arg.Any<CancellationToken>())
            .Returns(stakeholder);
        return (user, stakeholder);
    }

    private static SendEmailConfirmationReminderCommand CreateCommand(StakeholderReadModel stakeholder) =>
        new(1)
        {
            StakeholderId = stakeholder.StakeholderId,
            TenantId = stakeholder.TenantId
        };

    private SendEmailConfirmationReminderHandler CreateHandler() => new(
        Substitute.For<ICustomTelemetryContext>(),
        Substitute.For<ICurrentActorAccessor>(),
        _messageContext,
        _identityService,
        _stakeholderRepository,
        new EmailConfirmationOtpSender(_twoFactorOtpService, _commandSender, _clock),
        Substitute.For<IUnitOfWork>(),
        _clock,
        Substitute.For<ILogger<SendEmailConfirmationReminderHandler>>(),
        Substitute.For<IRepository<MessageInbox>>());

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
