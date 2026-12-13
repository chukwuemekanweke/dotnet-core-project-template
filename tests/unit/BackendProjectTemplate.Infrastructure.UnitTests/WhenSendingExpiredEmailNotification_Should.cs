using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Notifications.Entities;
using BackendProjectTemplate.Domain.Notifications.Specifications;
using BackendProjectTemplate.Domain.Providers.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using BackendProjectTemplate.Infrastructure.Notifications;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using DomainObservability = BackendProjectTemplate.Domain.Common.Observability.Observability;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed class WhenSendingExpiredEmailNotification_Should
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 19, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SuppressDeliveryWithoutCallingTransport()
    {
        var context = new DispatcherContext();
        var command = CreateCommand(deliverBeforeUtc: Now);

        var result = await context.Sut.SendAsync(command, CancellationToken.None);

        result.ShouldBeNull();
        await context.Transport.DidNotReceive().SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>());
        context.ShouldHaveSuppressed(suppressedAtUtc: Now);
    }

    [Fact]
    public async Task SuppressWhenTheDeadlinePassesDuringTemplateResolution()
    {
        var context = new DispatcherContext { AdvanceClockOnTemplateLookup = TimeSpan.FromMinutes(1) };
        var command = CreateCommand(deliverBeforeUtc: Now.AddSeconds(30));

        var result = await context.Sut.SendAsync(command, CancellationToken.None);

        result.ShouldBeNull();
        await context.Transport.DidNotReceive().SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>());
        context.ShouldHaveSuppressed(suppressedAtUtc: Now.AddMinutes(1));
    }

    [Fact]
    public async Task PassTheDeadlineToTheTransportAndSuppressWhenItSendsNothing()
    {
        var context = new DispatcherContext();
        context.Transport.SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>())
            .Returns(EmailTransportSendResult.DeadlinePassed);
        var command = CreateCommand(deliverBeforeUtc: Now.AddSeconds(1));

        var result = await context.Sut.SendAsync(command, CancellationToken.None);

        result.ShouldBeNull();
        await context.Transport.Received(1).SendAsync(
            Arg.Is<EmailDeliveryMessage>(message => message.DeliverBeforeUtc == Now.AddSeconds(1)),
            Arg.Any<CancellationToken>());
        context.ShouldHaveSuppressed(suppressedAtUtc: Now);
        context.Telemetry.DidNotReceive().AddCustomEvent(
            DomainObservability.EventNames.Notifications.EmailFailed,
            Arg.Any<Dictionary<string, string>>());
    }

    [Fact]
    public async Task SkipRedeliveryOfAlreadySuppressedMessage()
    {
        var context = new DispatcherContext();
        var command = CreateCommand(deliverBeforeUtc: Now.AddMinutes(-1));
        var existingLog = EmailNotificationLog.Create(
            command.MessageId,
            command.TenantId,
            command.CountryId,
            command.NotificationType,
            "en",
            new Dictionary<string, string>(),
            "recipient:hash",
            null,
            null,
            Now.AddMinutes(-3));
        existingLog.MarkSuppressed(EmailNotificationSuppressionReason.Expired, Now.AddMinutes(-1));
        context.LogRepository.FirstOrDefaultAsync(
                Arg.Any<EmailNotificationLogByMessageIdSpecification>(),
                Arg.Any<CancellationToken>())
            .Returns(existingLog);

        var result = await context.Sut.SendAsync(command, CancellationToken.None);

        result.ShouldBeNull();
        await context.Transport.DidNotReceive().SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>());
        await context.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeliverWithinTheDeliveryWindowOrWithoutADeadline(bool hasDeadline)
    {
        var context = new DispatcherContext();
        var command = CreateCommand(deliverBeforeUtc: hasDeadline ? Now.AddSeconds(1) : null);

        var result = await context.Sut.SendAsync(command, CancellationToken.None);

        result.ShouldNotBeNull();
        context.LogRepository.Received(1).Update(Arg.Is<EmailNotificationLog>(log =>
            log.DeliveryStatus == EmailDeliveryStatus.Sent &&
            log.SuppressionReason == null));
    }

    [Fact]
    public async Task PropagateCallerCancellationWithoutRecordingFailureOrExpiry()
    {
        var context = new DispatcherContext();
        using var cancellation = new CancellationTokenSource();
        context.Transport.SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>())
            .Returns<EmailTransportSendResult>(_ =>
            {
                cancellation.Cancel();
                throw new OperationCanceledException(cancellation.Token);
            });

        await Should.ThrowAsync<OperationCanceledException>(() =>
            context.Sut.SendAsync(CreateCommand(deliverBeforeUtc: Now.AddMinutes(5)), cancellation.Token));

        context.LogRepository.DidNotReceive().Update(Arg.Any<EmailNotificationLog>());
        context.Telemetry.DidNotReceiveWithAnyArgs().AddCustomEvent(default!, default!);
    }

    [Fact]
    public async Task RecordPermanentProviderRejectionAsTransportFailure()
    {
        var context = new DispatcherContext();
        context.Transport.SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<EmailTransportSendResult>(
                new EmailDeliveryRejectedException("The email provider rejected the request with HTTP status 422.")));

        await Should.ThrowAsync<EmailDeliveryRejectedException>(() =>
            context.Sut.SendAsync(CreateCommand(deliverBeforeUtc: null), CancellationToken.None));

        context.LogRepository.Received(1).Update(Arg.Is<EmailNotificationLog>(log =>
            log.FailureCategory == EmailNotificationFailureCategory.Transport &&
            log.FailureReason == "The email provider rejected the request with HTTP status 422." &&
            log.DeliveryStatus == EmailDeliveryStatus.Pending));
        context.Telemetry.Received(1).AddCustomEvent(
            DomainObservability.EventNames.Notifications.EmailFailed,
            Arg.Is<Dictionary<string, string>>(properties =>
                properties[DomainObservability.PropertyNames.Notifications.FailureCategory] == "Transport"));
    }

    private static SendNotificationCommand CreateCommand(DateTimeOffset? deliverBeforeUtc) =>
        new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            NotificationType.EmailConfirmationOtp,
            NotificationMedium.Email,
            new EmailNotificationContent(
                InfrastructureTestData.Email(),
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["OtpCode"] = "123456"
                }))
        {
            DeliverBeforeUtc = deliverBeforeUtc
        };

    private sealed class DispatcherContext
    {
        private DateTimeOffset utcNow = Now;

        public DispatcherContext()
        {
            var templateRoot = Path.Combine(Path.GetTempPath(), $"email-templates-{Guid.CreateVersion7():N}");
            var languageRoot = Path.Combine(templateRoot, "EmailTemplates", "TemplateSets", "default", "en");
            Directory.CreateDirectory(Path.Combine(languageRoot, "NotificationTypes"));
            File.WriteAllText(Path.Combine(languageRoot, "BaseTemplate.html"), "<html><body>{{:BodyHtml:}}</body></html>");
            File.WriteAllText(Path.Combine(languageRoot, "NotificationTypes", "ConfirmEmail.html"), "<p>{{:OtpCode:}}</p>");

            var providerRepository = Substitute.For<IReadRepository<Provider>>();
            var templateRepository = Substitute.For<IReadRepository<EmailNotificationTemplate>>();
            var hostEnvironment = Substitute.For<IHostEnvironment>();
            var timeProvider = Substitute.For<TimeProvider>();
            timeProvider.GetUtcNow().Returns(_ => utcNow);
            UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
            hostEnvironment.ContentRootPath.Returns(templateRoot);
            providerRepository.FirstOrDefaultAsync(Arg.Any<ActiveProviderByTypeSpecification>(), Arg.Any<CancellationToken>())
                .Returns(Provider.Create(ProviderType.Email, "Mailtrap", "mailtrap", true));
            templateRepository.FirstOrDefaultAsync(
                    Arg.Any<EmailNotificationTemplateByNotificationTypeSpecification>(),
                    Arg.Any<CancellationToken>())
                .Returns(_ =>
                {
                    utcNow += AdvanceClockOnTemplateLookup;
                    return EmailNotificationTemplate.Create(
                        NotificationType.EmailConfirmationOtp,
                        "Confirmation code",
                        "Confirm your email",
                        "ConfirmEmail.html");
                });
            Transport.ProviderKey.Returns("mailtrap");
            Transport.SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>())
                .Returns(new EmailTransportSendResult("provider-message-id"));

            Sut = new EmailNotificationDispatcher(
                providerRepository,
                templateRepository,
                Substitute.For<IReadRepository<Tenant>>(),
                Substitute.For<IReadRepository<Stakeholder>>(),
                LogRepository,
                [Transport],
                hostEnvironment,
                Options.Create(new EmailNotificationsOptions
                {
                    FromAddress = "no-reply@test.local",
                    FromName = "Backend Project Template"
                }),
                UnitOfWork,
                timeProvider,
                exportNotificationValidator: Substitute.For<IExportNotificationValidator>(),
                telemetry: Telemetry);
        }

        public TimeSpan AdvanceClockOnTemplateLookup { get; init; }
        public EmailNotificationDispatcher Sut { get; }
        public IRepository<EmailNotificationLog> LogRepository { get; } = Substitute.For<IRepository<EmailNotificationLog>>();
        public IEmailTransportProvider Transport { get; } = Substitute.For<IEmailTransportProvider>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        public ICustomTelemetryContext Telemetry { get; } = Substitute.For<ICustomTelemetryContext>();

        public void ShouldHaveSuppressed(DateTimeOffset suppressedAtUtc)
        {
            LogRepository.Received(1).Update(Arg.Is<EmailNotificationLog>(log =>
                log.DeliveryStatus == EmailDeliveryStatus.Suppressed &&
                log.SuppressionReason == EmailNotificationSuppressionReason.Expired &&
                log.SuppressedAtUtc == suppressedAtUtc &&
                log.SentAtUtc == null &&
                log.FailureCategory == null));
            Telemetry.Received(1).AddCustomEvent(
                DomainObservability.EventNames.Notifications.EmailSuppressed,
                Arg.Is<Dictionary<string, string>>(properties =>
                    properties[DomainObservability.PropertyNames.Notifications.SuppressionReason] == "Expired" &&
                    !properties.Values.Any(value => value.Contains("123456", StringComparison.Ordinal))));
        }
    }
}
