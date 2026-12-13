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

public sealed class WhenSendingEmailNotificationWithTenantTemplateSet_Should
{
    [Fact]
    public async Task FallBackToDefaultSetWhenTenantHasNoTemplates()
    {
        var context = new DispatcherContext();
        context.WriteTemplate("default", "BaseTemplate.html", "<html><body>default:{{:BodyHtml:}}</body></html>");
        context.WriteTemplate("default", Path.Combine("NotificationTypes", "SignInSuccessful.html"), "<p>default body</p>");
        context.ArrangeTenant("moveaex");

        await context.SendAsync();

        context.SentHtml.ShouldBe("<html><body>default:<p>default body</p></body></html>");
    }

    [Fact]
    public async Task PreferTenantFilesAndFallBackPerFile()
    {
        var context = new DispatcherContext();
        context.WriteTemplate("default", "BaseTemplate.html", "<html><body>default:{{:BodyHtml:}}</body></html>");
        context.WriteTemplate("default", Path.Combine("NotificationTypes", "SignInSuccessful.html"), "<p>default body</p>");
        context.WriteTemplate("moveaex", "BaseTemplate.html", "<html><body>moveaex:{{:BodyHtml:}}</body></html>");
        context.ArrangeTenant("moveaex");

        await context.SendAsync();

        context.SentHtml.ShouldBe("<html><body>moveaex:<p>default body</p></body></html>");
    }

    [Fact]
    public async Task UseDefaultSetWhenTenantIsUnknown()
    {
        var context = new DispatcherContext();
        context.WriteTemplate("default", "BaseTemplate.html", "<html><body>default:{{:BodyHtml:}}</body></html>");
        context.WriteTemplate("default", Path.Combine("NotificationTypes", "SignInSuccessful.html"), "<p>default body</p>");

        await context.SendAsync();

        context.SentHtml.ShouldBe("<html><body>default:<p>default body</p></body></html>");
    }

    private sealed class DispatcherContext
    {
        private readonly Guid _tenantId = Guid.CreateVersion7();
        private readonly string _templateSetsRoot;
        private readonly IReadRepository<Tenant> _tenantRepository = Substitute.For<IReadRepository<Tenant>>();
        private readonly IEmailTransportProvider _transport = Substitute.For<IEmailTransportProvider>();
        private readonly EmailNotificationDispatcher _sut;

        public DispatcherContext()
        {
            var contentRoot = Path.Combine(Path.GetTempPath(), $"email-templates-{Guid.CreateVersion7():N}");
            _templateSetsRoot = Path.Combine(contentRoot, "EmailTemplates", "TemplateSets");

            var providerRepository = Substitute.For<IReadRepository<Provider>>();
            var templateRepository = Substitute.For<IReadRepository<EmailNotificationTemplate>>();
            var hostEnvironment = Substitute.For<IHostEnvironment>();
            var unitOfWork = Substitute.For<IUnitOfWork>();
            var timeProvider = Substitute.For<TimeProvider>();
            timeProvider.GetUtcNow().Returns(DateTimeOffset.UtcNow);
            unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
            hostEnvironment.ContentRootPath.Returns(contentRoot);
            providerRepository.FirstOrDefaultAsync(Arg.Any<ActiveProviderByTypeSpecification>(), Arg.Any<CancellationToken>())
                .Returns(Provider.Create(ProviderType.Email, "Mailtrap", "mailtrap", true));
            templateRepository.FirstOrDefaultAsync(
                    Arg.Any<EmailNotificationTemplateByNotificationTypeSpecification>(),
                    Arg.Any<CancellationToken>())
                .Returns(EmailNotificationTemplate.Create(
                    NotificationType.SignInSuccessful,
                    "Sign-in successful notification",
                    "Successful sign-in",
                    "SignInSuccessful.html"));
            _transport.ProviderKey.Returns("mailtrap");
            _transport.SendAsync(Arg.Any<EmailDeliveryMessage>(), Arg.Any<CancellationToken>())
                .Returns(new EmailTransportSendResult("mailtrap-message-id"));

            _sut = new EmailNotificationDispatcher(
                providerRepository,
                templateRepository,
                _tenantRepository,
                Substitute.For<IReadRepository<Stakeholder>>(),
                Substitute.For<IRepository<EmailNotificationLog>>(),
                [_transport],
                hostEnvironment,
                Options.Create(new EmailNotificationsOptions
                {
                    FromAddress = "no-reply@test.local",
                    FromName = "Backend Project Template"
                }),
                unitOfWork,
                timeProvider,
                Substitute.For<IExportNotificationValidator>());
        }

        public string SentHtml { get; private set; } = string.Empty;

        public void WriteTemplate(string templateSet, string relativePath, string content)
        {
            var path = Path.Combine(_templateSetsRoot, templateSet, "en", relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        public void ArrangeTenant(string brandKey) =>
            _tenantRepository.FirstOrDefaultAsync(
                    Arg.Any<TenantByIdSpecification>(),
                    Arg.Any<CancellationToken>())
                .Returns(Tenant.Create(_tenantId, "Tenant", brandKey));

        public async Task SendAsync()
        {
            await _sut.SendAsync(
                new SendNotificationCommand(
                    _tenantId,
                    Guid.CreateVersion7(),
                    NotificationType.SignInSuccessful,
                    NotificationMedium.Email,
                    new EmailNotificationContent(InfrastructureTestData.Email(), new Dictionary<string, string>())),
                CancellationToken.None);

            var message = (EmailDeliveryMessage)_transport.ReceivedCalls()
                .Single(call => call.GetMethodInfo().Name == nameof(IEmailTransportProvider.SendAsync))
                .GetArguments()[0]!;
            SentHtml = message.HtmlBody;
        }
    }
}
