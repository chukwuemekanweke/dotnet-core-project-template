using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Notifications;
using Mailtrap;
using Mailtrap.Configuration;
using Mailtrap.Core.Exceptions;
using Mailtrap.Emails;
using Mailtrap.Emails.Requests;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using System.Net;

namespace BackendProjectTemplate.Infrastructure.Notifications;

/// <param name="httpMessageHandler">Test seam for the Mailtrap SDK's HTTP pipeline; null in production.</param>
internal sealed class MailtrapEmailTransportProvider(
    IOptions<EmailNotificationsOptions> options,
    TimeProvider timeProvider,
    ILogger<MailtrapEmailTransportProvider> logger,
    HttpMessageHandler? httpMessageHandler = null) : IEmailTransportProvider
{
    private readonly ResiliencePipeline retryPipeline = new ResiliencePipelineBuilder { TimeProvider = timeProvider }
        .AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromSeconds(2),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            ShouldHandle = arguments => ValueTask.FromResult(
                !arguments.Context.CancellationToken.IsCancellationRequested &&
                arguments.Outcome.Exception is { } exception &&
                IsTransient(exception))
        })
        .Build();

    public string ProviderKey => EmailProviderKeys.Mailtrap;

    public async Task<EmailTransportSendResult> SendAsync(EmailDeliveryMessage message, CancellationToken cancellationToken)
    {
        var mailtrapOptions = options.Value.Mailtrap;
        mailtrapOptions.Validate();

        using var factory = new MailtrapClientFactory(
            new MailtrapClientOptions(mailtrapOptions.ApiToken),
            httpMessageHandler is null ? null : builder => builder.ConfigurePrimaryHttpMessageHandler(() => httpMessageHandler));
        var emailClient = ResolveEmailClient(factory.CreateClient(), mailtrapOptions);
        var request = CreateRequest(message);
        var deadlinePassed = false;
        string? providerMessageId = null;

        try
        {
            await retryPipeline.ExecuteAsync(
                async token =>
                {
                    // Checked before every attempt, so a retry never sends after the deadline. An attempt that is
                    // already in flight is not cancelled: if the provider accepts it, the send is recorded.
                    if (message.DeliverBeforeUtc is { } deliverBeforeUtc && timeProvider.GetUtcNow() >= deliverBeforeUtc)
                    {
                        deadlinePassed = true;
                        return;
                    }

                    var response = await emailClient.Send(request, token);
                    providerMessageId = response.MessageIds.FirstOrDefault();
                },
                cancellationToken);
        }
        catch (Exception exception) when (IsPermanent(exception))
        {
            // Provider error details can echo request content such as recipients, so only the status is kept.
            var status = exception is HttpRequestFailedException failed ? (int)failed.StatusCode : (int?)null;
            logger.LogWarning("Mailtrap permanently rejected an email request with status {StatusCode}.", status);
            throw new EmailDeliveryRejectedException(status is null
                ? "The email provider request failed validation."
                : $"The email provider rejected the request with HTTP status {status}.");
        }

        if (deadlinePassed)
        {
            return EmailTransportSendResult.DeadlinePassed;
        }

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
            .Html(message.HtmlBody);

        foreach (var cc in message.Cc ?? [])
        {
            request.Cc(cc);
        }

        foreach (var bcc in message.Bcc ?? [])
        {
            request.Bcc(bcc);
        }

        return request;
    }

    /// <summary>
    /// Connection failures, HttpClient timeouts, 408, 429 and 5xx are transient. Every other provider status
    /// is permanent. Caller cancellation is never treated as transient (see the retry predicate).
    /// </summary>
    internal static bool IsTransient(Exception exception) => exception switch
    {
        HttpRequestFailedException failed => IsTransientStatus(failed.StatusCode),
        HttpRequestException => true,
        TimeoutException => true,
        OperationCanceledException { InnerException: TimeoutException } => true,
        _ => false
    };

    internal static bool IsPermanent(Exception exception) =>
        exception is RequestValidationException ||
        (exception is HttpRequestFailedException failed && !IsTransientStatus(failed.StatusCode));

    private static bool IsTransientStatus(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests ||
        (int)statusCode >= 500;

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
