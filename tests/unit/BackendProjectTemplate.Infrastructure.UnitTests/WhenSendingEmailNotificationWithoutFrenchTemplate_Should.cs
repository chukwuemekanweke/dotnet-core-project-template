using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Notifications.Entities;
using BackendProjectTemplate.Domain.Notifications.Specifications;
using BackendProjectTemplate.Domain.Providers.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using BackendProjectTemplate.Infrastructure.Notifications;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed class WhenSendingEmailNotificationWithoutFrenchTemplate_Should
{
    [Fact]
    public async Task FallBackToEnglishAndRecordRenderedLanguage()
    {
        var templateRoot = Path.Combine(Path.GetTempPath(), $"email-templates-{Guid.CreateVersion7():N}");
        var notificationDirectory = Path.Combine(
            templateRoot,
            "EmailTemplates",
            "TemplateSets",
            "default",
            "en",
            "NotificationTypes");
        Directory.CreateDirectory(notificationDirectory);
        await File.WriteAllTextAsync(
            Path.Combine(templateRoot, "EmailTemplates", "TemplateSets", "default", "en", "BaseTemplate.html"),
            "<html><body>{{:raw:BodyHtml:}}</body></html>");
        await File.WriteAllTextAsync(
            Path.Combine(notificationDirectory, "AccountCreated.html"),
            "<p>Hello {{:FirstName:}}</p>");

        var providerRepository = Substitute.For<IReadRepository<Provider>>();
        var templateRepository = Substitute.For<IReadRepository<EmailNotificationTemplate>>();
        var tenantRepository = Substitute.For<IReadRepository<Tenant>>();
        var logRepository = Substitute.For<IRepository<EmailNotificationLog>>();
        var transportProvider = Substitute.For<IEmailTransportProvider>();
        var hostEnvironment = Substitute.For<IHostEnvironment>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(DateTimeOffset.UtcNow);
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);

        providerRepository.FirstOrDefaultAsync(
                Arg.Any<ActiveProviderByTypeSpecification>(),
                Arg.Any<CancellationToken>())
            .Returns(Provider.Create(ProviderType.Email, "Mailtrap", "mailtrap", true));
        templateRepository.FirstOrDefaultAsync(
                Arg.Any<EmailNotificationTemplateByNotificationTypeSpecification>(),
                Arg.Any<CancellationToken>())
            .Returns(
                (EmailNotificationTemplate?)null,
                EmailNotificationTemplate.Create(
                    NotificationType.AccountCreated,
                    "en",
                    "Account created",
                    "Welcome {{:FirstName:}}",
                    "Welcome {{:FirstName:}}",
                    "AccountCreated.html"));
        transportProvider.ProviderKey.Returns("mailtrap");
        transportProvider.SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>())
            .Returns(new EmailTransportSendResult("provider-message-id"));
        hostEnvironment.ContentRootPath.Returns(templateRoot);

        var sut = new EmailNotificationDispatcher(
            providerRepository,
            templateRepository,
            tenantRepository,
            logRepository,
            [transportProvider],
            hostEnvironment,
            Options.Create(new EmailNotificationsOptions
            {
                FromAddress = "no-reply@test.local",
                FromName = "Backend Project Template",
                TemplateSetsRootPath = "EmailTemplates/TemplateSets"
            }),
            unitOfWork,
            timeProvider);
        var command = new SendNotificationCommand(
            Guid.Empty,
            Guid.CreateVersion7(),
            NotificationType.AccountCreated,
            NotificationMedium.Email,
            new EmailNotificationContent(
                InfrastructureTestData.Email(),
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["FirstName"] = "Ada"
                }))
        {
            Language = "fr-CA"
        };

        await sut.SendAsync(command, CancellationToken.None);

        await transportProvider.Received(1).SendAsync(
            Arg.Is<EmailDeliveryMessage>(message =>
                message.Subject == "Welcome Ada" &&
                message.HtmlBody.Contains("Hello Ada", StringComparison.Ordinal)),
            Arg.Any<CancellationToken>());
        logRepository.Received(1).Update(Arg.Is<EmailNotificationLog>(log =>
            log.Language == "en" && log.TemplateVersion != null));
    }
}
