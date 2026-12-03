using BackendProjectTemplate.Consumer.Authentication;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Authentication.EmailConfirmed;

public sealed class When_HandlingUserEmailConfirmed_Should
{
    private readonly IStakeholderReadModelRepository _stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
    private readonly ICommandSender _commandSender = Substitute.For<ICommandSender>();
    private readonly IMessageContext _messageContext = Substitute.For<IMessageContext>();

    public When_HandlingUserEmailConfirmed_Should()
    {
        _messageContext.CorrelationId.Returns(Guid.CreateVersion7().ToString("N"));
    }

    [Fact]
    public async Task SendWelcomeEmailWithIdDerivedFromTheEvent()
    {
        var stakeholder = ArrangeStakeholder();
        var message = CreateMessage(stakeholder);

        await CreateHandler().HandleAsync(message, CancellationToken.None);

        await _commandSender.Received(1).SendAsync(
            Arg.Is<SendNotificationCommand>(command =>
                command.NotificationType == NotificationType.AccountCreated &&
                command.StakeholderId == stakeholder.StakeholderId &&
                command.TenantId == stakeholder.TenantId &&
                command.MessageId == NotificationMessageId.Derive(message.MessageId, NotificationType.AccountCreated, null) &&
                ((EmailNotificationContent)command.NotificationContent).To == stakeholder.EmailAddress &&
                ((EmailNotificationContent)command.NotificationContent).Content["FirstName"] == stakeholder.FirstName),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProduceTheSameNotificationIdWhenTheEventIsProcessedAgain()
    {
        var stakeholder = ArrangeStakeholder();
        var message = CreateMessage(stakeholder);
        var sentIds = new List<Guid>();
        await _commandSender.SendAsync(Arg.Do<SendNotificationCommand>(command => sentIds.Add(command.MessageId)), Arg.Any<CancellationToken>());

        await CreateHandler().HandleAsync(message, CancellationToken.None);
        await CreateHandler().HandleAsync(message, CancellationToken.None);

        sentIds.Count.ShouldBe(2);
        sentIds.Distinct().Count().ShouldBe(1);
    }

    [Fact]
    public async Task RejectEventWithUnknownStakeholder()
    {
        var message = new UserEmailConfirmed { StakeholderId = Guid.CreateVersion7(), TenantId = Guid.CreateVersion7() };

        await Should.ThrowAsync<CannotProcessMessageNonTransientException>(
            () => CreateHandler().HandleAsync(message, CancellationToken.None));

        await _commandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    private StakeholderReadModel ArrangeStakeholder()
    {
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
        _stakeholderRepository.GetByStakeholderIdAsync(stakeholder.StakeholderId, Arg.Any<CancellationToken>())
            .Returns(stakeholder);
        return stakeholder;
    }

    private static UserEmailConfirmed CreateMessage(StakeholderReadModel stakeholder) =>
        new()
        {
            StakeholderId = stakeholder.StakeholderId,
            TenantId = stakeholder.TenantId
        };

    private UserEmailConfirmedHandler CreateHandler() => new(
        Substitute.For<ICustomTelemetryContext>(),
        Substitute.For<ICurrentActorAccessor>(),
        _messageContext,
        _stakeholderRepository,
        _commandSender,
        Substitute.For<IUnitOfWork>(),
        TimeProvider.System,
        Substitute.For<ILogger<UserEmailConfirmedHandler>>(),
        Substitute.For<IRepository<MessageInbox>>());
}
