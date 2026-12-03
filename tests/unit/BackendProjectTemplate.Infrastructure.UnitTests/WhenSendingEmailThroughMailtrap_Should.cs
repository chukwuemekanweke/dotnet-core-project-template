using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Infrastructure.Notifications;
using Mailtrap.Core.Exceptions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using System.Net;
using System.Text;
using System.Text.Json;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

// Drives the installed Mailtrap SDK through a stub HTTP handler, so failures surface as the SDK's real exceptions.
public sealed class WhenSendingEmailThroughMailtrap_Should
{
    private const string Recipient = "recipient@test.local";
    private static readonly DateTimeOffset Start = new(2026, 12, 3, 19, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task RetryTransientStatusesAndLeaveExhaustedFailuresRedeliverable(HttpStatusCode statusCode)
    {
        var context = new TransportContext(_ => Respond(statusCode));

        var exception = await Should.ThrowAsync<HttpRequestFailedException>(() => context.SendAsync());

        exception.StatusCode.ShouldBe(statusCode);
        context.Attempts.ShouldBe(4);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task RejectPermanentStatusesWithoutRetryOrProviderDetail(HttpStatusCode statusCode)
    {
        var context = new TransportContext(_ => Respond(statusCode, $$"""{"errors":["'to' address is invalid: {{Recipient}}"]}"""));

        var exception = await Should.ThrowAsync<EmailDeliveryRejectedException>(() => context.SendAsync());

        exception.Message.ShouldBe($"The email provider rejected the request with HTTP status {(int)statusCode}.");
        exception.InnerException.ShouldBeNull();
        context.Attempts.ShouldBe(1);
    }

    [Fact]
    public async Task RetryConnectionFailuresAndHttpClientTimeouts()
    {
        var context = new TransportContext(attempt => attempt switch
        {
            1 => throw new HttpRequestException("Connection refused"),
            2 => throw new TaskCanceledException("HttpClient.Timeout elapsed", new TimeoutException()),
            _ => Accepted()
        });

        var result = await context.SendAsync();

        result.ProviderMessageId.ShouldBe("mailtrap-message-id");
        context.Attempts.ShouldBe(3);
    }

    [Fact]
    public async Task StopWithoutRetryWhenTheCallerCancels()
    {
        using var cancellation = new CancellationTokenSource();
        var context = new TransportContext(_ =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        });

        await Should.ThrowAsync<OperationCanceledException>(() => context.SendAsync(cancellationToken: cancellation.Token));

        context.Attempts.ShouldBe(1);
    }

    [Fact]
    public async Task SendNothingWhenTheDeadlinePassedBeforeTheFirstAttempt()
    {
        var context = new TransportContext(_ => Accepted());

        var result = await context.SendAsync(deliverBeforeUtc: Start);

        result.ShouldBe(EmailTransportSendResult.DeadlinePassed);
        context.Attempts.ShouldBe(0);
    }

    [Fact]
    public async Task StopRetryingWhenTheDeadlinePassesDuringBackoff()
    {
        var context = new TransportContext(_ => Respond(HttpStatusCode.ServiceUnavailable));

        var result = await context.SendAsync(deliverBeforeUtc: Start.AddMilliseconds(1));

        result.ShouldBe(EmailTransportSendResult.DeadlinePassed);
        context.Attempts.ShouldBe(1);
        context.Clock.GetUtcNow().ShouldBeGreaterThan(Start.AddMilliseconds(1));
    }

    [Fact]
    public async Task RecordAcceptanceAfterTransientFailureWithinTheDeadline()
    {
        var context = new TransportContext(attempt => attempt == 1 ? Respond(HttpStatusCode.BadGateway) : Accepted());

        var result = await context.SendAsync(deliverBeforeUtc: Start.AddMinutes(10));

        result.ProviderMessageId.ShouldBe("mailtrap-message-id");
        context.Attempts.ShouldBe(2);
    }

    [Fact]
    public async Task RecordAcceptanceEvenWhenTheDeadlinePassesWhileTheRequestIsInFlight()
    {
        TransportContext? context = null;
        context = new TransportContext(_ =>
        {
            context!.Clock.Advance(TimeSpan.FromMinutes(1));
            return Accepted();
        });

        var result = await context.SendAsync(deliverBeforeUtc: Start.AddSeconds(1));

        result.ProviderMessageId.ShouldBe("mailtrap-message-id");
    }

    [Fact]
    public async Task SendHtmlOnlyRequestWithRecipients()
    {
        var context = new TransportContext(_ => Accepted());

        await context.SendAsync();

        using var request = JsonDocument.Parse(context.LastRequestBody!);
        var root = request.RootElement;
        root.GetProperty("subject").GetString().ShouldBe("Subject");
        root.GetProperty("html").GetString().ShouldBe("<p>Hello</p>");
        root.TryGetProperty("text", out _).ShouldBeFalse();
        root.GetProperty("from").GetProperty("email").GetString().ShouldBe("no-reply@test.local");
        root.GetProperty("to")[0].GetProperty("email").GetString().ShouldBe(Recipient);
        root.GetProperty("cc")[0].GetProperty("email").GetString().ShouldBe("cc@test.local");
        root.GetProperty("bcc")[0].GetProperty("email").GetString().ShouldBe("bcc@test.local");
    }

    private static HttpResponseMessage Accepted() =>
        Respond(HttpStatusCode.OK, """{"success":true,"message_ids":["mailtrap-message-id"]}""");

    private static HttpResponseMessage Respond(HttpStatusCode statusCode, string body = "") =>
        new(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class TransportContext
    {
        private readonly StubHandler handler;

        public TransportContext(Func<int, HttpResponseMessage> respond)
        {
            handler = new StubHandler(respond);
            Sut = new MailtrapEmailTransportProvider(
                Options.Create(new EmailNotificationsOptions
                {
                    Mailtrap = new EmailNotificationsOptions.MailtrapOptions { ApiToken = "test-token" }
                }),
                Clock,
                NullLogger<MailtrapEmailTransportProvider>.Instance,
                handler);
        }

        public SteppingTimeProvider Clock { get; } = new(Start);

        public MailtrapEmailTransportProvider Sut { get; }

        public int Attempts => handler.Attempts;

        public string? LastRequestBody => handler.LastRequestBody;

        public Task<EmailTransportSendResult> SendAsync(
            DateTimeOffset? deliverBeforeUtc = null,
            CancellationToken cancellationToken = default) =>
            Sut.SendAsync(
                new EmailDeliveryMessage(
                    "no-reply@test.local",
                    "Backend Project Template",
                    Recipient,
                    "Subject",
                    "<p>Hello</p>",
                    ["cc@test.local"],
                    ["bcc@test.local"],
                    deliverBeforeUtc),
                cancellationToken);
    }

    private sealed class StubHandler(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Attempts++;
            LastRequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            var response = respond(Attempts);
            response.RequestMessage = request;
            return response;
        }
    }

    // Retry delays complete immediately and move the clock forward by the requested delay.
    private sealed class SteppingTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset utcNow = start;

        public override DateTimeOffset GetUtcNow() => utcNow;

        public void Advance(TimeSpan duration) => utcNow += duration;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Advance(dueTime);
            return new Timer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }
}
