using BackendProjectTemplate.Consumer.Authentication;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Authentication.AdminRoleChange;

public sealed class When_HandlingAdminRoleChanged_Should
{
    private readonly IStakeholderReadModelRepository _stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
    private readonly ICommandSender _commandSender = Substitute.For<ICommandSender>();
    private readonly IMessageContext _messageContext = Substitute.For<IMessageContext>();
    private readonly StakeholderReadModel _recipient = CreateStakeholder("Ada", "Lovelace");
    private readonly StakeholderReadModel _actor = CreateStakeholder("Chidi", "Nwosu");

    public When_HandlingAdminRoleChanged_Should()
    {
        _messageContext.CorrelationId.Returns(Guid.CreateVersion7().ToString("N"));
        _stakeholderRepository.GetByStakeholderIdAsync(_recipient.StakeholderId, Arg.Any<CancellationToken>()).Returns(_recipient);
        _stakeholderRepository.GetByAppUserIdAsync(_actor.AppUserId, Arg.Any<CancellationToken>()).Returns(_actor);
    }

    [Theory]
    [InlineData(AdminRoleChangeKinds.Assigned, "You’ve been given the Finance officer role", "Chidi Nwosu gave you the Finance officer role.")]
    [InlineData(AdminRoleChangeKinds.Removed, "Your Finance officer role was removed", "Chidi Nwosu removed your Finance officer role.")]
    public async Task EmailTheAffectedUserWithRoleAndActor(string changeKind, string heading, string summary)
    {
        var message = CreateMessage(changeKind);

        await CreateHandler().HandleAsync(message, CancellationToken.None);

        await _commandSender.Received(1).SendAsync(
            Arg.Is<SendNotificationCommand>(command =>
                command.NotificationType == NotificationType.AdminRoleChanged &&
                command.StakeholderId == _recipient.StakeholderId &&
                command.MessageId == NotificationMessageId.Derive(message.MessageId, NotificationType.AdminRoleChanged, null) &&
                ((EmailNotificationContent)command.NotificationContent).To == _recipient.EmailAddress &&
                ((EmailNotificationContent)command.NotificationContent).Content["Heading"] == heading &&
                ((EmailNotificationContent)command.NotificationContent).Content["ChangeSummary"] == summary),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FallBackToGenericActorWhenTheActorHasNoProfile()
    {
        var message = CreateMessage(AdminRoleChangeKinds.Assigned) with { ActorUserId = Guid.CreateVersion7() };

        await CreateHandler().HandleAsync(message, CancellationToken.None);

        await _commandSender.Received(1).SendAsync(
            Arg.Is<SendNotificationCommand>(command =>
                ((EmailNotificationContent)command.NotificationContent).Content["ChangeSummary"].StartsWith("An administrator ")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendNothingWhenTheStakeholderBelongsToAnotherUser()
    {
        var message = CreateMessage(AdminRoleChangeKinds.Assigned) with { TargetUserId = Guid.CreateVersion7() };

        await CreateHandler().HandleAsync(message, CancellationToken.None);

        await _commandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task RejectUnknownRoles()
    {
        var message = CreateMessage(AdminRoleChangeKinds.Assigned) with { RoleName = "Superuser" };

        await Should.ThrowAsync<CannotProcessMessageNonTransientException>(
            () => CreateHandler().HandleAsync(message, CancellationToken.None));
    }

    private AdminRoleChanged CreateMessage(string changeKind) =>
        new()
        {
            StakeholderId = _recipient.StakeholderId,
            TenantId = _recipient.TenantId,
            TargetUserId = _recipient.AppUserId,
            ActorUserId = _actor.AppUserId,
            RoleName = ApplicationRoles.FinanceOfficer,
            ChangeKind = changeKind
        };

    private static StakeholderReadModel CreateStakeholder(string firstName, string lastName) =>
        new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            ConsumerTestData.Email(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            firstName,
            lastName,
            null,
            true);

    private AdminRoleChangedHandler CreateHandler() => new(
        Substitute.For<ICustomTelemetryContext>(),
        Substitute.For<ICurrentActorAccessor>(),
        _messageContext,
        _stakeholderRepository,
        _commandSender,
        Substitute.For<IUnitOfWork>(),
        TimeProvider.System,
        Substitute.For<ILogger<AdminRoleChangedHandler>>(),
        Substitute.For<IRepository<MessageInbox>>());
}
