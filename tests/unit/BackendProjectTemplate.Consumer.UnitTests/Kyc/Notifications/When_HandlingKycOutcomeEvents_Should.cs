using BackendProjectTemplate.Consumer.Kyc;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;

namespace BackendProjectTemplate.Consumer.UnitTests.Kyc.Notifications;

public sealed class When_HandlingKycOutcomeEvents_Should
{
    private readonly IStakeholderReadModelRepository _stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
    private readonly ICommandSender _commandSender = Substitute.For<ICommandSender>();
    private readonly IMessageContext _messageContext = Substitute.For<IMessageContext>();
    private readonly StakeholderReadModel _stakeholder;

    public When_HandlingKycOutcomeEvents_Should()
    {
        _messageContext.CorrelationId.Returns(Guid.CreateVersion7().ToString("N"));
        _stakeholder = new StakeholderReadModel(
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
        _stakeholderRepository.GetByStakeholderIdAsync(_stakeholder.StakeholderId, Arg.Any<CancellationToken>())
            .Returns(_stakeholder);
    }

    [Fact]
    public async Task SendVerifiedEmailKeyedToTheAttempt()
    {
        var verificationId = Guid.CreateVersion7();

        await CreateVerifiedHandler().HandleAsync(
            new StakeholderKycVerified { StakeholderId = _stakeholder.StakeholderId, TenantId = _stakeholder.TenantId, KycVerificationId = verificationId },
            CancellationToken.None);

        await _commandSender.Received(1).SendAsync(
            Arg.Is<SendNotificationCommand>(command =>
                command.NotificationType == NotificationType.KycVerified &&
                command.StakeholderId == _stakeholder.StakeholderId &&
                command.TenantId == _stakeholder.TenantId &&
                command.MessageId == NotificationMessageId.Derive(verificationId, NotificationType.KycVerified, null)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendRejectedEmailWithoutProviderDetails()
    {
        var verificationId = Guid.CreateVersion7();

        await CreateRejectedHandler().HandleAsync(
            new StakeholderKycRejected { StakeholderId = _stakeholder.StakeholderId, TenantId = _stakeholder.TenantId, KycVerificationId = verificationId },
            CancellationToken.None);

        await _commandSender.Received(1).SendAsync(
            Arg.Is<SendNotificationCommand>(command =>
                command.NotificationType == NotificationType.KycRejected &&
                command.MessageId == NotificationMessageId.Derive(verificationId, NotificationType.KycRejected, null) &&
                ((EmailNotificationContent)command.NotificationContent).Content.Keys.SequenceEqual(new[] { "FirstName" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendNothingWhenTheEventTenantDoesNotOwnTheStakeholder()
    {
        await CreateVerifiedHandler().HandleAsync(
            new StakeholderKycVerified { StakeholderId = _stakeholder.StakeholderId, TenantId = Guid.CreateVersion7(), KycVerificationId = Guid.CreateVersion7() },
            CancellationToken.None);
        await CreateRejectedHandler().HandleAsync(
            new StakeholderKycRejected { StakeholderId = _stakeholder.StakeholderId, TenantId = Guid.CreateVersion7(), KycVerificationId = Guid.CreateVersion7() },
            CancellationToken.None);

        await _commandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    private StakeholderKycVerifiedHandler CreateVerifiedHandler() => new(
        Substitute.For<ICustomTelemetryContext>(),
        Substitute.For<ICurrentActorAccessor>(),
        _messageContext,
        _stakeholderRepository,
        _commandSender,
        Substitute.For<IUnitOfWork>(),
        TimeProvider.System,
        Substitute.For<ILogger<StakeholderKycVerifiedHandler>>(),
        Substitute.For<IRepository<MessageInbox>>());

    private StakeholderKycRejectedHandler CreateRejectedHandler() => new(
        Substitute.For<ICustomTelemetryContext>(),
        Substitute.For<ICurrentActorAccessor>(),
        _messageContext,
        _stakeholderRepository,
        _commandSender,
        Substitute.For<IUnitOfWork>(),
        TimeProvider.System,
        Substitute.For<ILogger<StakeholderKycRejectedHandler>>(),
        Substitute.For<IRepository<MessageInbox>>());
}
