using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Notifications.Entities;
using BackendProjectTemplate.Domain.Notifications.Specifications;
using BackendProjectTemplate.Domain.Providers.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Specifications;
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
        context.LogRepository.Received(1).Update(Arg.Is<EmailNotificationLog>(log =>
            log.DeliveryStatus == EmailDeliveryStatus.Suppressed &&
            log.SuppressionReason == EmailNotificationSuppressionReason.Expired &&
            log.SuppressedAtUtc == Now &&
            log.SentAtUtc == null));
        context.Telemetry.Received(1).AddCustomEvent(
            DomainObservability.EventNames.Notifications.EmailSuppressed,
            Arg.Is<Dictionary<string, string>>(properties =>
                properties[DomainObservability.PropertyNames.Notifications.SuppressionReason] == "Expired" &&
                !properties.Values.Any(value => value.Contains("123456", StringComparison.Ordinal))));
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

    [Fact]
    public async Task DeliverAndRecordBrandWhileWithinDeliveryWindow()
    {
        var context = new DispatcherContext();
        var command = CreateCommand(deliverBeforeUtc: Now.AddSeconds(1));

        var result = await context.Sut.SendAsync(command, CancellationToken.None);

        result.ShouldNotBeNull();
        context.LogRepository.Received(1).Update(Arg.Is<EmailNotificationLog>(log =>
            log.DeliveryStatus == EmailDeliveryStatus.Sent &&
            log.BrandKey == "default" &&
            log.SuppressionReason == null));
    }

    private static SendNotificationCommand CreateCommand(DateTimeOffset deliverBeforeUtc) =>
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
        public DispatcherContext()
        {
            var templateRoot = Path.Combine(Path.GetTempPath(), $"email-templates-{Guid.CreateVersion7():N}");
            var languageRoot = Path.Combine(templateRoot, "EmailTemplates", "TemplateSets", "default", "en");
            Directory.CreateDirectory(Path.Combine(languageRoot, "NotificationTypes"));
            File.WriteAllText(Path.Combine(languageRoot, "BaseTemplate.html"), "<html><body>{{:raw:BodyHtml:}}</body></html>");
            File.WriteAllText(Path.Combine(languageRoot, "NotificationTypes", "ConfirmEmail.html"), "<p>{{:OtpCode:}}</p>");

            var providerRepository = Substitute.For<IReadRepository<Provider>>();
            var templateRepository = Substitute.For<IReadRepository<EmailNotificationTemplate>>();
            var tenantRepository = Substitute.For<IReadRepository<Tenant>>();
            var hostEnvironment = Substitute.For<IHostEnvironment>();
            var timeProvider = Substitute.For<TimeProvider>();
            timeProvider.GetUtcNow().Returns(Now);
            UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
            hostEnvironment.ContentRootPath.Returns(templateRoot);
            providerRepository.FirstOrDefaultAsync(Arg.Any<ActiveProviderByTypeSpecification>(), Arg.Any<CancellationToken>())
                .Returns(Provider.Create(ProviderType.Email, "Mailtrap", "mailtrap", true));
            templateRepository.FirstOrDefaultAsync(
                    Arg.Any<EmailNotificationTemplateByNotificationTypeSpecification>(),
                    Arg.Any<CancellationToken>())
                .Returns(EmailNotificationTemplate.Create(
                    NotificationType.EmailConfirmationOtp,
                    "Confirmation code",
                    "Confirm your email",
                    "ConfirmEmail.html"));
            tenantRepository.FirstOrDefaultAsync(Arg.Any<TenantByIdSpecification>(), Arg.Any<CancellationToken>())
                .Returns(Tenant.Create(Guid.CreateVersion7(), "Default", "default"));
            Transport.ProviderKey.Returns("mailtrap");
            Transport.SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>())
                .Returns(new EmailTransportSendResult("provider-message-id"));

            Sut = new EmailNotificationDispatcher(
                providerRepository,
                templateRepository,
                tenantRepository,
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
                telemetry: Telemetry);
        }

        public EmailNotificationDispatcher Sut { get; }
        public IRepository<EmailNotificationLog> LogRepository { get; } = Substitute.For<IRepository<EmailNotificationLog>>();
        public IEmailTransportProvider Transport { get; } = Substitute.For<IEmailTransportProvider>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        public ICustomTelemetryContext Telemetry { get; } = Substitute.For<ICustomTelemetryContext>();
    }
}
