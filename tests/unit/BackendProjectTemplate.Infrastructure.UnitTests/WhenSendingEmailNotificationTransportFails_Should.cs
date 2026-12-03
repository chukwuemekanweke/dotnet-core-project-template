using BackendProjectTemplate.Contracts.Commands.Notifications;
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

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed class WhenSendingEmailNotificationTransportFails_Should
{
    [Fact]
    public async Task PersistSafeTransportFailureCategory()
    {
        var tenantId = Guid.CreateVersion7();
        var templateRoot = Path.Combine(Path.GetTempPath(), $"email-templates-{Guid.CreateVersion7():N}");
        var templateDirectory = Path.Combine(
            templateRoot,
            "EmailTemplates",
            "TemplateSets",
            "default",
            "en",
            "NotificationTypes");
        Directory.CreateDirectory(templateDirectory);
        await File.WriteAllTextAsync(
            Path.Combine(templateRoot, "EmailTemplates", "TemplateSets", "default", "en", "BaseTemplate.html"),
            "<html><body>{{:raw:BodyHtml:}}</body></html>");
        await File.WriteAllTextAsync(
            Path.Combine(templateDirectory, "SignInSuccessful.html"),
            "<p>IP address: {{:IpAddress:}}</p>");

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
            .Returns(EmailNotificationTemplate.Create(
                NotificationType.SignInSuccessful,
                "Sign-in notification",
                "New sign-in",
                "SignInSuccessful.html"));
        tenantRepository.FirstOrDefaultAsync(
                Arg.Any<TenantByIdSpecification>(),
                Arg.Any<CancellationToken>())
            .Returns(Tenant.Create(tenantId, "Default", "default"));
        transportProvider.ProviderKey.Returns("mailtrap");
        transportProvider.SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<EmailTransportSendResult>(
                new HttpRequestException("provider detail must not be persisted")));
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
            tenantId,
            Guid.CreateVersion7(),
            NotificationType.SignInSuccessful,
            NotificationMedium.Email,
            new EmailNotificationContent(
                InfrastructureTestData.Email(),
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["IpAddress"] = "192.0.2.1"
                }));

        await Should.ThrowAsync<HttpRequestException>(() => sut.SendAsync(command, CancellationToken.None));

        logRepository.Received(1).Update(Arg.Is<EmailNotificationLog>(log =>
            log.FailureCategory == EmailNotificationFailureCategory.Transport &&
            log.FailureReason == "Email transport failed after retries." &&
            !log.FailureReason.Contains("provider detail", StringComparison.Ordinal)));
        await unitOfWork.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
