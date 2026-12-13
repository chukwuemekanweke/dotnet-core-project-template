using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Notifications.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BackendProjectTemplate.Infrastructure.Notifications;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddNotificationServices(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment = false)
    {
        var options = configuration
            .GetSection(EmailNotificationsOptions.SectionName)
            .Get<EmailNotificationsOptions>()
            ?? throw new InvalidOperationException(
                $"Configuration section '{EmailNotificationsOptions.SectionName}' is required.");

        options.Validate(isDevelopment);

        services.Configure<EmailNotificationsOptions>(configuration.GetSection(EmailNotificationsOptions.SectionName));
        services.AddScoped<IEmailNotificationService, EmailNotificationDispatcher>();
        services.AddScoped<IExportNotificationValidator, ExportNotificationValidator>();
        services.AddScoped<IEmailTransportProvider, MailtrapEmailTransportProvider>();

        return services;
    }

    public static IServiceCollection AddNotificationWebhookServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<EmailNotificationsOptions>(configuration.GetSection(EmailNotificationsOptions.SectionName));
        services.AddScoped<IMailtrapWebhookSignatureValidator, MailtrapWebhookSignatureValidator>();

        return services;
    }
}
