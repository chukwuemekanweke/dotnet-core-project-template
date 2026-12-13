using BackendProjectTemplate.Contracts.Commands.Notifications;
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

public sealed class WhenSendingOptionalEmailNotification_Should
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 19, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(NotificationType.SubscriptionRenewalReminder)]
    [InlineData(NotificationType.UpcomingRenewal)]
    public async Task SuppressOptionalReminderForOptedOutStakeholder(NotificationType notificationType)
    {
        var context = new DispatcherContext();
        var stakeholder = context.ArrangeStakeholder(billingReminders: false);

        var result = await context.Sut.SendAsync(
            CreateCommand(notificationType, stakeholder), CancellationToken.None);

        result.ShouldBeNull();
        await context.Transport.DidNotReceive().SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>());
        context.LogRepository.Received(1).Update(Arg.Is<EmailNotificationLog>(log =>
            log.DeliveryStatus == EmailDeliveryStatus.Suppressed &&
            log.SuppressionReason == EmailNotificationSuppressionReason.OptedOut &&
            log.SentAtUtc == null));
        context.Telemetry.Received(1).AddCustomEvent(
            DomainObservability.EventNames.Notifications.EmailSuppressed,
            Arg.Is<Dictionary<string, string>>(properties =>
                properties[DomainObservability.PropertyNames.Notifications.SuppressionReason] == "OptedOut"));
    }

    [Fact]
    public async Task DeliverMandatoryNoticeEvenWhenOptedOut()
    {
        var context = new DispatcherContext();
        var stakeholder = context.ArrangeStakeholder(billingReminders: false);

        var result = await context.Sut.SendAsync(
            CreateCommand(NotificationType.SignInSuccessful, stakeholder), CancellationToken.None);

        result.ShouldNotBeNull();
        var sent = (EmailDeliveryMessage)context.Transport.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(IEmailTransportProvider.SendAsync)).GetArguments()[0]!;
        sent.HtmlBody.ShouldNotContain("https://portal.test/preferences");
    }

    [Fact]
    public async Task DeliverOptionalReminderWithPreferencesLinkWhenEnabled()
    {
        var context = new DispatcherContext();
        var stakeholder = context.ArrangeStakeholder(billingReminders: true);

        var result = await context.Sut.SendAsync(
            CreateCommand(NotificationType.SubscriptionRenewalReminder, stakeholder), CancellationToken.None);

        result.ShouldNotBeNull();
        var sent = (EmailDeliveryMessage)context.Transport.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(IEmailTransportProvider.SendAsync)).GetArguments()[0]!;
        sent.HtmlBody.ShouldContain("https://portal.test/preferences");
    }

    [Fact]
    public async Task IgnorePreferenceOfStakeholderInAnotherTenant()
    {
        var context = new DispatcherContext();
        var stakeholder = context.ArrangeStakeholder(billingReminders: false);
        var command = new SendNotificationCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            NotificationType.SubscriptionRenewalReminder,
            NotificationMedium.Email,
            new EmailNotificationContent(InfrastructureTestData.Email(), new Dictionary<string, string>(StringComparer.Ordinal)))
        {
            StakeholderId = stakeholder.Id
        };

        var result = await context.Sut.SendAsync(command, CancellationToken.None);

        result.ShouldNotBeNull();
    }

    private static SendNotificationCommand CreateCommand(NotificationType notificationType, Stakeholder stakeholder) =>
        new(
            stakeholder.TenantId,
            stakeholder.CountryId,
            notificationType,
            NotificationMedium.Email,
            new EmailNotificationContent(InfrastructureTestData.Email(), new Dictionary<string, string>(StringComparer.Ordinal)))
        {
            StakeholderId = stakeholder.Id
        };

    private sealed class DispatcherContext
    {
        private readonly IReadRepository<Stakeholder> _stakeholderRepository = Substitute.For<IReadRepository<Stakeholder>>();

        public DispatcherContext()
        {
            var templateRoot = Path.Combine(Path.GetTempPath(), $"email-templates-{Guid.CreateVersion7():N}");
            var languageRoot = Path.Combine(templateRoot, "EmailTemplates", "TemplateSets", "default", "en");
            Directory.CreateDirectory(Path.Combine(languageRoot, "NotificationTypes"));
            File.WriteAllText(
                Path.Combine(languageRoot, "BaseTemplate.html"),
                "<html><body>{{:BodyHtml:}}{{?EmailPreferencesUrl}}<a href=\"{{:url:EmailPreferencesUrl:}}\">Email preferences</a>{{/EmailPreferencesUrl}}</body></html>");
            File.WriteAllText(Path.Combine(languageRoot, "NotificationTypes", "Body.html"), "<p>Body</p>");

            var providerRepository = Substitute.For<IReadRepository<Provider>>();
            var templateRepository = Substitute.For<IReadRepository<EmailNotificationTemplate>>();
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
                    NotificationType.SubscriptionRenewalReminder,
                    "Reminder",
                    "Subject",
                    "Body.html"));
            Transport.ProviderKey.Returns("mailtrap");
            Transport.SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>())
                .Returns(new EmailTransportSendResult("provider-message-id"));

            Sut = new EmailNotificationDispatcher(
                providerRepository,
                templateRepository,
                Substitute.For<IReadRepository<Tenant>>(),
                _stakeholderRepository,
                LogRepository,
                [Transport],
                hostEnvironment,
                Options.Create(new EmailNotificationsOptions
                {
                    FromAddress = "no-reply@test.local",
                    FromName = "Backend Project Template",
                    UserPortalBaseUrl = "https://portal.test",
                    AdminPortalBaseUrl = "https://admin.test"
                }),
                UnitOfWork,
                timeProvider,
                exportNotificationValidator: Substitute.For<IExportNotificationValidator>(),
                telemetry: Telemetry);
        }

        public EmailNotificationDispatcher Sut { get; }
        public IRepository<EmailNotificationLog> LogRepository { get; } = Substitute.For<IRepository<EmailNotificationLog>>();
        public IEmailTransportProvider Transport { get; } = Substitute.For<IEmailTransportProvider>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        public ICustomTelemetryContext Telemetry { get; } = Substitute.For<ICustomTelemetryContext>();

        public Stakeholder ArrangeStakeholder(bool billingReminders)
        {
            var stakeholder = Stakeholder.Create(
                Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "Ada", "Lovelace");
            stakeholder.SetBillingReminderEmails(billingReminders);
            _stakeholderRepository.GetByIdAsync(stakeholder.Id, Arg.Any<CancellationToken>()).Returns(stakeholder);
            return stakeholder;
        }
    }
}
