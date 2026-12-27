using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Application.FinancialDocuments.Rendering;
using BackendProjectTemplate.Consumer.Analytics;
using BackendProjectTemplate.Consumer.Authentication;
using BackendProjectTemplate.Consumer.Exports;
using BackendProjectTemplate.Consumer.FinancialDocuments;
using BackendProjectTemplate.Consumer.Kyc;
using BackendProjectTemplate.Consumer.Notifications;
using BackendProjectTemplate.Consumer.Payments;
using BackendProjectTemplate.Consumer.Storage;
using BackendProjectTemplate.Consumer.Subscriptions;
using BackendProjectTemplate.Contracts.Commands.Exports;
using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Contracts.Commands.Payments;
using BackendProjectTemplate.Contracts.Commands.Storage;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Infrastructure.FinancialDocuments;
using BackendProjectTemplate.Infrastructure.Messaging;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer.DependencyInjection;
using AdminRoleChangedEvent = BackendProjectTemplate.Contracts.Events.AdminRoleChanged;
using EmailDeliveryWebhookReceivedEvent = BackendProjectTemplate.Contracts.Events.EmailDeliveryWebhookReceived;
using KycWebhookReceivedEvent = BackendProjectTemplate.Contracts.Events.KycWebhookReceived;
using ResetPassword = BackendProjectTemplate.Contracts.Commands.Authentication.ResetPasswordCommand;
using SendEmailConfirmationOtp = BackendProjectTemplate.Contracts.Commands.Authentication.SendEmailConfirmationOtpCommand;
using SendEmailConfirmationReminder = BackendProjectTemplate.Contracts.Commands.Authentication.SendEmailConfirmationReminderCommand;
using SendNotification = BackendProjectTemplate.Contracts.Commands.Notifications.SendNotificationCommand;
using StakeholderKycRejectedEvent = BackendProjectTemplate.Contracts.Events.StakeholderKycRejected;
using StakeholderKycVerifiedEvent = BackendProjectTemplate.Contracts.Events.StakeholderKycVerified;
using SuccessfulPaymentConfirmedEvent = BackendProjectTemplate.Contracts.Events.SuccessfulPaymentConfirmed;
using UnsuccessfulPaymentConcludedEvent = BackendProjectTemplate.Contracts.Events.UnsuccessfulPaymentConcluded;
using UserAccessTokenRefreshedEvent = BackendProjectTemplate.Contracts.Events.UserAccessTokenRefreshed;
using UserActivityObservedEvent = BackendProjectTemplate.Contracts.Events.UserActivityObserved;
using UserCreatedEvent = BackendProjectTemplate.Contracts.Events.UserCreated;
using UserEmailConfirmedEvent = BackendProjectTemplate.Contracts.Events.UserEmailConfirmed;
using UserPasswordResetCompletedEvent = BackendProjectTemplate.Contracts.Events.UserPasswordResetCompleted;
using UserSecurityActivityOccurredEvent = BackendProjectTemplate.Contracts.Events.UserSecurityActivityOccurred;
using UserSignInFailedEvent = BackendProjectTemplate.Contracts.Events.UserSignInFailed;
using UserSignInSuccessfulEvent = BackendProjectTemplate.Contracts.Events.UserSignInSuccessful;

namespace BackendProjectTemplate.Consumer;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSubscribers(
        this IServiceCollection services,
        IConfiguration configuration,
        string hostEnvironmentName)
    {
        services.AddScoped<ISecurityActivityIpAddressResolver, SecurityActivityIpAddressResolver>();
        services.AddScoped<EmailConfirmationOtpSender>();
        var reminderOptions = configuration.GetSection(EmailConfirmationReminderOptions.SectionName).Get<EmailConfirmationReminderOptions>()
            ?? new EmailConfirmationReminderOptions();
        reminderOptions.Validate();
        services.Configure<EmailConfirmationReminderOptions>(configuration.GetSection(EmailConfirmationReminderOptions.SectionName));
        services.Configure<SubscriptionRenewalOptions>(configuration.GetSection(SubscriptionRenewalOptions.SectionName));
        var issuanceOptions = configuration.GetSection(FinancialDocumentIssuanceOptions.SectionName).Get<FinancialDocumentIssuanceOptions>()
            ?? new FinancialDocumentIssuanceOptions();
        issuanceOptions.Validate();
        services.Configure<FinancialDocumentIssuanceOptions>(configuration.GetSection(FinancialDocumentIssuanceOptions.SectionName));
        services.AddScoped<InvoiceDraftIssuer>();
        services.AddScoped<SubscriptionRenewalInvoiceIssuer>();
        services.AddScoped<SubscriptionRenewalCharger>();
        services.AddScoped<SubscriptionNotificationRecipients>();
        services.AddScoped<IExportGenerator, AdministrativeAuditExportGenerator>();
        services.AddScoped<IExportGenerator, InvoicePdfExportGenerator>();
        services.AddScoped<IExportGenerator, ReceiptPdfExportGenerator>();
        services.AddSingleton<IFinancialDocumentPdfRenderer, SkiaFinancialDocumentPdfRenderer>();
        services.AddHostedService<ExportTemporaryFileCleanupService>();
        var upcomingRenewalNoticeOptions = configuration.GetSection(UpcomingRenewalNoticeOptions.SectionName).Get<UpcomingRenewalNoticeOptions>()
            ?? new UpcomingRenewalNoticeOptions();
        upcomingRenewalNoticeOptions.Validate();
        services.Configure<UpcomingRenewalNoticeOptions>(configuration.GetSection(UpcomingRenewalNoticeOptions.SectionName));

        var options = configuration
            .GetSection(RabbitMqMessagingOptions.SectionName)
            .Get<RabbitMqMessagingOptions>()
            ?? throw new InvalidOperationException($"Configuration section '{RabbitMqMessagingOptions.SectionName}' is required.");

        options.Validate();
        var topology = RabbitMqTopology.Create(options, hostEnvironmentName);
        services.AddSingleton(topology);

        var subscriberConfig = new SubscriberConfig
        {
            ServiceName = options.ServiceName,
            HostName = options.HostName,
            Port = options.Port,
            UserName = options.UserName,
            Password = options.Password,
            VirtualHost = options.VirtualHost,
            SubscriptionName = topology.EventsSubscriptionName,
            ExchangeName = topology.EventsExchange,
            PrefetchCount = 5,
            MaxRetryCount = 10,
            ConcurrentMessageCount = 1
        };

        var consumerConfig = new ConsumerConfig
        {
            ServiceName = options.ServiceName,
            HostName = options.HostName,
            Port = options.Port,
            UserName = options.UserName,
            Password = options.Password,
            VirtualHost = options.VirtualHost,
            QueueName = topology.CommandsQueueName,
            ExchangeName = topology.CommandsExchange,
            PrefetchCount = 5,
            MaxRetryCount = 10,
            ConcurrentMessageCount = 1
        };

        services
            .AddSubscriber(subscriberConfig, builder => builder
                .AddHandler<UserCreatedEvent, UserCreatedHandler>()
                .AddHandler<UserEmailConfirmedEvent, UserEmailConfirmedHandler>()
                .AddHandler<UserPasswordResetCompletedEvent, UserPasswordResetCompletedHandler>()
                .AddHandler<UserSignInSuccessfulEvent, UserSignInSuccessfulHandler>()
                .AddHandler<UserActivityObservedEvent, UserActivityObservedHandler>()
                .AddHandler<UserAccessTokenRefreshedEvent, UserAccessTokenRefreshedHandler>()
                .AddHandler<UserSignInFailedEvent, UserSignInFailedHandler>()
                .AddHandler<UserSecurityActivityOccurredEvent, UserSecurityActivityOccurredHandler>()
                .AddHandler<AdminRoleChangedEvent, AdminRoleChangedHandler>()
                .AddHandler<EmailDeliveryWebhookReceivedEvent, EmailDeliveryWebhookReceivedHandler>()
                .AddHandler<KycWebhookReceivedEvent, KycWebhookReceivedHandler>()
                .AddHandler<StakeholderKycVerifiedEvent, StakeholderKycVerifiedHandler>()
                .AddHandler<StakeholderKycRejectedEvent, StakeholderKycRejectedHandler>()
                .AddHandler<SuccessfulPaymentConfirmedEvent, SuccessfulPaymentConfirmedHandler>()
                .AddHandler<UnsuccessfulPaymentConcludedEvent, UnsuccessfulPaymentConcludedHandler>())
            .AddConsumer(consumerConfig, builder => builder
                .AddHandler<ResetPassword, ResetPasswordHandler>()
                .AddHandler<SendEmailConfirmationOtp, SendEmailConfirmationOtpHandler>()
                .AddHandler<SendEmailConfirmationReminder, SendEmailConfirmationReminderHandler>()
                .AddHandler<SendNotification, SendNotificationHandler>()
                .AddHandler<CreditWalletCommand, CreditWalletHandler>()
                .AddHandler<GenerateFinancialDocumentsForPaymentCommand, GenerateFinancialDocumentsForPaymentHandler>()
                .AddHandler<IssueSubscriptionRenewalInvoiceCommand, IssueSubscriptionRenewalInvoiceHandler>()
                .AddHandler<VoidSubscriptionRenewalInvoiceCommand, VoidSubscriptionRenewalInvoiceHandler>()
                .AddHandler<ActivateSubscriptionCommand, ActivateSubscriptionHandler>()
                .AddHandler<RenewSubscriptionCommand, RenewSubscriptionHandler>()
                .AddHandler<RetrySubscriptionRenewalCommand, RetrySubscriptionRenewalHandler>()
                .AddHandler<ReconcileSubscriptionRenewalCommand, ReconcileSubscriptionRenewalHandler>()
                .AddHandler<SendSubscriptionRenewalReminderCommand, SendSubscriptionRenewalReminderHandler>()
                .AddHandler<ExpireSubscriptionCommand, ExpireSubscriptionHandler>()
                .AddHandler<ActivateAllocatedSubscriptionCommand, ActivateAllocatedSubscriptionHandler>()
                .AddHandler<SendSubscriptionNotificationCommand, SendSubscriptionNotificationHandler>()
                .AddHandler<SendUpcomingRenewalNoticeCommand, SendUpcomingRenewalNoticeHandler>()
                .AddHandler<DeleteQuarantinedObject, DeleteQuarantinedObjectHandler>()
                .AddHandler<GenerateExportCommand, GenerateExportHandler>())
            .AddHostedService(serviceProvider => new Worker(
                serviceProvider.GetRequiredKeyedService<ISubscriber>(subscriberConfig.Key),
                serviceProvider.GetRequiredKeyedService<IConsumer>(consumerConfig.Key),
                serviceProvider.GetRequiredService<ILogger<Worker>>(),
                serviceProvider.GetRequiredService<WorkerReadinessState>(),
                serviceProvider.GetRequiredService<TimeProvider>()));

        return services;
    }
}
