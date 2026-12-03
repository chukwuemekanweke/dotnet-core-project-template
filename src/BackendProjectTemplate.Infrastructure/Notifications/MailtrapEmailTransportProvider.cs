using BackendProjectTemplate.Domain.Notifications;
using Mailtrap;
using Mailtrap.Configuration;
using Mailtrap.Emails;
using Mailtrap.Emails.Requests;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using System.Net;

namespace BackendProjectTemplate.Infrastructure.Notifications;

internal sealed class MailtrapEmailTransportProvider(
    IOptions<EmailNotificationsOptions> options,
    ILogger<MailtrapEmailTransportProvider> logger) : IEmailTransportProvider
{
    private static readonly ResiliencePipeline RetryPipeline = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromSeconds(2),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            ShouldHandle = new PredicateBuilder().Handle<Exception>(IsTransient)
        })
        .Build();

    public string ProviderKey => EmailProviderKeys.Mailtrap;

    public async Task<EmailTransportSendResult> SendAsync(EmailDeliveryMessage message, CancellationToken cancellationToken)
    {
        var mailtrapOptions = options.Value.Mailtrap;
        mailtrapOptions.Validate();

        using var factory = new MailtrapClientFactory(new MailtrapClientOptions(mailtrapOptions.ApiToken));
        var client = factory.CreateClient();
        var request = CreateRequest(message);
        var emailClient = ResolveEmailClient(client, mailtrapOptions);
        string? providerMessageId = null;

        await RetryPipeline.ExecuteAsync(
            async token =>
            {
                var response = await emailClient.Send(request, token);
                providerMessageId = response.MessageIds.FirstOrDefault();
            },
            cancellationToken);

        if (string.IsNullOrWhiteSpace(providerMessageId))
        {
            logger.LogError("Mailtrap did not return a provider message ID for an accepted email request.");
            throw new InvalidOperationException("Mailtrap did not return a provider message ID.");
        }

        return new EmailTransportSendResult(providerMessageId);
    }

    internal static SendEmailRequest CreateRequest(EmailDeliveryMessage message)
    {
        var request = SendEmailRequest
            .Create()
            .From(message.FromAddress, message.FromName)
            .To(message.To)
            .Subject(message.Subject)
            .Html(message.HtmlBody)
            .Text(message.TextBody);

        if (message.Cc is not null)
        {
            foreach (var cc in message.Cc)
            {
                request.Cc(cc);
            }
        }

        if (message.Bcc is not null)
        {
            foreach (var bcc in message.Bcc)
            {
                request.Bcc(bcc);
            }
        }

        return request;
    }

    internal static bool IsTransient(Exception exception) => exception switch
    {
        TimeoutException => true,
        HttpRequestException { StatusCode: null } => true,
        HttpRequestException { StatusCode: HttpStatusCode.RequestTimeout or (HttpStatusCode)429 } => true,
        HttpRequestException { StatusCode: >= HttpStatusCode.InternalServerError } => true,
        _ => false
    };

    private static ISendEmailClient ResolveEmailClient(
        IMailtrapClient client,
        EmailNotificationsOptions.MailtrapOptions options)
    {
        if (options.InboxId.HasValue)
        {
            return client.Test(options.InboxId.Value);
        }

        return options.UseBulkApi ? client.Bulk() : client.Email();
    }

}
