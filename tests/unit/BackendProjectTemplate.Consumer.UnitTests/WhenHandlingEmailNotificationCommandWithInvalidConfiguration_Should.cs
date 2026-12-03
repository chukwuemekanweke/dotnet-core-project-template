using BackendProjectTemplate.Consumer.Notifications;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests;

public sealed class WhenHandlingEmailNotificationCommandWithInvalidConfiguration_Should
{
    public static TheoryData<Exception> NonRetryableFailures => new()
    {
        new NotificationConfigurationException("No email provider is configured."),
        new EmailDeliveryRejectedException("The email provider rejected the request with HTTP status 422.")
    };

    [Theory]
    [MemberData(nameof(NonRetryableFailures))]
    public async Task ThrowNonTransientException(Exception failure)
    {
        var (handler, command, messageInboxRepository) = CreateHandler(failure);

        var exception = await Should.ThrowAsync<CannotProcessMessageNonTransientException>(() =>
            handler.HandleAsync(command, CancellationToken.None));

        exception.Message.ShouldBe(failure.Message);
        await messageInboxRepository.DidNotReceive().AddAsync(Arg.Any<MessageInbox>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PropagateTransientFailuresSoTheMessageIsRedelivered()
    {
        var failure = new HttpRequestException("Connection refused");
        var (handler, command, messageInboxRepository) = CreateHandler(failure);

        var exception = await Should.ThrowAsync<HttpRequestException>(() => handler.HandleAsync(command, CancellationToken.None));

        exception.ShouldBeSameAs(failure);
        await messageInboxRepository.DidNotReceive().AddAsync(Arg.Any<MessageInbox>(), Arg.Any<CancellationToken>());
    }

    private static (SendNotificationHandler Handler, SendNotificationCommand Command, IRepository<MessageInbox> Inbox) CreateHandler(
        Exception failure)
    {
        var emailNotificationService = Substitute.For<IEmailNotificationService>();
        var messageInboxRepository = Substitute.For<IRepository<MessageInbox>>();
        var messageContext = Substitute.For<IMessageContext>();
        messageContext.CorrelationId.Returns(Guid.CreateVersion7().ToString("N"));
        var command = new SendNotificationCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            NotificationType.AccountLocked,
            NotificationMedium.Email,
            new EmailNotificationContent(
                ConsumerTestData.Email(),
                new Dictionary<string, string>
                {
                    ["LockedUntilUtc"] = "2026-04-11T00:00:00.0000000+00:00"
                }));

        emailNotificationService
            .SendAsync(command, Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<EmailNotificationSendResult?>(failure));

        var handler = new SendNotificationHandler(
            Substitute.For<ICustomTelemetryContext>(),
            Substitute.For<ICurrentActorAccessor>(),
            messageContext,
            emailNotificationService,
            Substitute.For<IUnitOfWork>(),
            TimeProvider.System,
            messageInboxRepository,
            Substitute.For<ILogger<SendNotificationHandler>>());

        return (handler, command, messageInboxRepository);
    }
}
